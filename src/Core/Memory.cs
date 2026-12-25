using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jarvis;

public enum RecordType { Note, Reminder, User, Assistant, Action, Frequent, Event }
public sealed record Entry(long Id,RecordType Kind,string Text,long Created,long Due=0,int Times=0)
{
    public string When=>DateTimeOffset.FromUnixTimeSeconds(Due==0?Created:Due).ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    public override string ToString()=>Kind==RecordType.Frequent?$"{Text}  ·  {Times}":$"{When}    {Text}";
}

// API SQLite incorporada en Windows. Única conexión, sentencias enlazadas y operaciones serializadas.
public sealed partial class LocalMemory : IDisposable
{
    const string Native="winsqlite3.dll";
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string path,out nint db,int flags,nint vfs);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close_v2(nint db);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_prepare_v2(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,int bytes,out nint stmt,nint tail);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_bind_text(nint stmt,int param,[MarshalAs(UnmanagedType.LPUTF8Str)]string value,int bytes,nint flags);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(nint stmt);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(nint stmt);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]static extern nint sqlite3_column_text(nint stmt,int col);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_count(nint stmt);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_busy_timeout(nint db,int ms);
    [DllImport(Native,CallingConvention=CallingConvention.Cdecl)]static extern long sqlite3_last_insert_rowid(nint db);
    nint db;
    readonly object sync=new();
    public string? Warning{get;private set;}
    public static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public LocalMemory(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try{Open(path);}
        catch(InvalidDataException)
        {
            Dispose();
            string suffix=".respaldo-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
            foreach(string ext in new[]{"","-wal","-shm","-journal"})
                if(File.Exists(path+ext))File.Move(path+ext,path+ext+suffix);
            Open(path);
            Warning="La base de datos estaba dañada. Conservé una copia local para recuperación.";
        }
    }
    void Open(string path)
    {
        if(sqlite3_open_v2(path,out db,6|0x10000,0)!=0)
        {Dispose();throw new IOException("No se puede abrir la memoria local. Revisa el acceso a la carpeta de datos.");}
        sqlite3_busy_timeout(db,1500);
        if(Query("PRAGMA quick_check(1)")[0][0]!="ok")throw new InvalidDataException("SQLite");
        Query("PRAGMA secure_delete=ON");
        Query("PRAGMA trusted_schema=OFF");
        Query("PRAGMA cache_size=-768");
        Query("CREATE TABLE IF NOT EXISTS prefs(id INTEGER PRIMARY KEY, value TEXT NOT NULL)");
        Query("CREATE TABLE IF NOT EXISTS entries(id INTEGER PRIMARY KEY AUTOINCREMENT, kind INTEGER NOT NULL, body TEXT NOT NULL, stamp INTEGER NOT NULL, due INTEGER NOT NULL DEFAULT 0, times INTEGER NOT NULL DEFAULT 0)");
        Query("CREATE INDEX IF NOT EXISTS idx_kind ON entries(kind,stamp)");
        Query("CREATE INDEX IF NOT EXISTS idx_due ON entries(due)");
    }
    List<string[]> Query(string sql,params object[] values)
    {
        lock(sync)
        {
            ObjectDisposedException.ThrowIf(db==0,this);
            static void Check(int code)
            {
                if(code==0)return;
                if(code is 11 or 26)throw new InvalidDataException("Archivo de memoria no válido.");
                throw new IOException($"SQLite devolvió el código {code}.");
            }
            Check(sqlite3_prepare_v2(db,sql,-1,out nint stmt,0));
            try
            {
                for(int i=0;i<values.Length;i++)
                    Check(sqlite3_bind_text(stmt,i+1,values[i].ToString()??"",-1,-1));
                List<string[]> result=[];
                int code;
                while((code=sqlite3_step(stmt))==100)
                {
                    var fields=new string[sqlite3_column_count(stmt)];
                    for(int i=0;i<fields.Length;i++)fields[i]=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,i))??"";
                    result.Add(fields);
                }
                if(code!=101)Check(code);
                return result;
            }
            finally{sqlite3_finalize(stmt);}
        }
    }
    public Preferences Load()
    {
        var row=Query("SELECT value FROM prefs WHERE id=1").FirstOrDefault();
        if(row==null)return new(){Performance=Hardware.Read().Recommended};
        try
        {
            var p=JsonSerializer.Deserialize<Preferences>(row[0],Wire.Json)??throw new InvalidDataException();
            p.Validate();return p;
        }
        catch(Exception ex) when(ex is JsonException or InvalidDataException or ArgumentException)
        {
            Warning="Revisa las preferencias recuperadas. Micrófono y permisos de escritura desactivados.";
            return new(){Permissions=[]};
        }
    }
    public void Save(Preferences p)
    {
        p.Validate();
        Query("INSERT OR REPLACE INTO prefs(id,value) VALUES(1,?)",JsonSerializer.Serialize(p,Wire.Json));
        Retain(p.HistoryDays);
    }
    public void Retain(int days)
    {
        Query("DELETE FROM entries WHERE kind IN (2,3,4,6) AND stamp<=?",Now-86400L*days);
        Query("DELETE FROM entries WHERE kind IN (2,3,4,6) AND id NOT IN (SELECT id FROM entries WHERE kind IN (2,3,4,6) ORDER BY id DESC LIMIT 1500)");
    }
    public static bool Sensitive(string text)=>Regex.IsMatch(text,@"(?i)\b(contraseñ[ao]|password|passphrase|token|secret[oa]?|clave|credenciales?|api[_ -]?key|tarjeta de cr[eé]dito|pin)\b|(?:\d[\s-]?){13,19}|[A-Za-z0-9_+-]{36,}",RegexOptions.CultureInvariant);
    public long Add(RecordType type,string value,long due=0)
    {
        if(type!=RecordType.Event && Sensitive(value))return 0;
        value=value.Replace("\0","").Trim();
        if(value.Length==0)return 0;
        lock(sync)
        {
            Query("INSERT INTO entries(kind,body,stamp,due,times) VALUES(?,?,?,?,1)",(int)type,value[..Math.Min(value.Length,12000)],Now,due);
            return sqlite3_last_insert_rowid(db);
        }
    }
    public void Used(string name)
    {
        lock(sync)
        {
            var hit=Query("SELECT id FROM entries WHERE kind=5 AND body=? LIMIT 1",name);
            if(hit.Count==0)Add(RecordType.Frequent,name);
            else Query("UPDATE entries SET times=times+1,stamp=? WHERE id=?",Now,hit[0][0]);
        }
    }
    static Entry Parse(string[] row)=>new(long.Parse(row[0]),(RecordType)int.Parse(row[1]),row[2],long.Parse(row[3]),long.Parse(row[4]),int.Parse(row[5]));
    public List<Entry> Read(RecordType? type=null,int limit=500,string term="")
    {
        string filter=type==null?"kind IN(2,3)":"kind=?";
        string sort=type switch{RecordType.Reminder=>"due,id",RecordType.Frequent=>"times DESC,id DESC",_=>"id DESC"};
        var parameters=new List<object>();
        if(type!=null)parameters.Add((int)type);
        parameters.Add("%"+term+"%");parameters.Add(Math.Clamp(limit,1,20000));
        return Query($"SELECT * FROM entries WHERE {filter} AND body LIKE ? ORDER BY {sort} LIMIT ?",parameters.ToArray()).Select(Parse).ToList();
    }
    public List<Entry> Due()=>Query("SELECT * FROM entries WHERE kind=1 AND due>0 AND due<=? ORDER BY due LIMIT 16",Now).Select(Parse).ToList();
    public void Edit(Entry item)
    {
        if(Sensitive(item.Text)||item.Text.Length is 0 or >12000)throw new InvalidOperationException("Evita datos sensibles. El texto debe tener de 1 a 12.000 caracteres.");
        Query("UPDATE entries SET body=?,due=? WHERE id=? AND kind=?",item.Text,item.Due,item.Id,(int)item.Kind);
    }
    public void Delete(long id)=>Query("DELETE FROM entries WHERE id=?",id);
    public void Clear(RecordType? kind)
    {
        if(kind==null)Query("DELETE FROM entries WHERE kind IN (2,3)");
        else Query("DELETE FROM entries WHERE kind=?",(int)kind);
    }
    public void Reset()
    {
        lock(sync)
        {
            Query("BEGIN IMMEDIATE");
            try{Query("DELETE FROM entries");Query("DELETE FROM prefs");Query("COMMIT");}
            catch{Query("ROLLBACK");throw;}
            Query("VACUUM");
        }
    }
    public void Export(string path)
    {
        lock(sync)
        {
            var value=new{version=1,preferences=Load(),entries=Query("SELECT * FROM entries ORDER BY id").Select(Parse)};
            File.WriteAllText(path,JsonSerializer.Serialize(value,new JsonSerializerOptions(Wire.Json){WriteIndented=true}),new UTF8Encoding(false));
        }
    }
    public void Dispose(){lock(sync){if(db!=0)sqlite3_close_v2(db);db=0;}}
}
