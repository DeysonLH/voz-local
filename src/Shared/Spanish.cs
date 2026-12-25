using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jarvis;

public static partial class Spanish
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-PE");
    private static readonly string[] Small = ("cero uno dos tres cuatro cinco seis siete ocho nueve diez once doce trece catorce quince dieciséis diecisiete dieciocho diecinueve veinte veintiuno veintidós veintitrés veinticuatro veinticinco veintiséis veintisiete veintiocho veintinueve").Split();
    private static readonly string[] Tens = "cero diez veinte treinta cuarenta cincuenta sesenta setenta ochenta noventa".Split();
    private static readonly string[] Hundreds = "cero ciento doscientos trescientos cuatrocientos quinientos seiscientos setecientos ochocientos novecientos".Split();
    public static string Number(long x)
    {
        if (x < 0) return x == long.MinValue ? "menos " + Digits("9223372036854775808") : "menos " + Number(-x);
        if (x < 30) return Small[x];
        if (x < 100) return Tens[x/10] + (x%10==0 ? "" : " y "+ Small[x%10]);
        if (x == 100) return "cien";
        string More(long divisor) => x % divisor == 0 ? "" : " " + Number(x%divisor);
        if (x < 1000) return Hundreds[x/100] + More(100);
        if (x < 1000000) return (x/1000==1 ? "mil" : Apocope(Number(x/1000))+" mil") + More(1000);
        if (x < 1000000000000) return (x/1000000==1 ? "un millón" : Apocope(Number(x/1000000))+" millones") + More(1000000);
        return Digits(x.ToString(CultureInfo.InvariantCulture));
    }
    private static string Apocope(string s) => Regex.Replace(s.Replace("veintiuno","veintiún"),@"uno$","un");
    private static string Digits(string s) => string.Join(" ",s.Select(c=>Small[c-'0']));
    public static string Clock(DateTime time)
    {
        int h=time.Hour%12;
        if(h==0)h=12;
        string hour=h==1?"Es la una":"Son las "+Number(h);
        string minute=time.Minute switch{0=>" en punto",15=>" y cuarto",30=>" y media",_=>" y "+Number(time.Minute)};
        string day=time.Hour switch{<5=>" de la madrugada",<12=>" de la mañana",<19=>" de la tarde",_=>" de la noche"};
        if(time.Hour==12 && time.Minute==0)return "Es mediodía.";
        if(time.Hour==0 && time.Minute==0)return "Es medianoche.";
        return hour+minute+day+".";
    }
    public static string Key(string s)
    {
        var b = new StringBuilder();
        bool space = false;
        foreach (var c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                if(space && b.Length>0) b.Append(' ');
                b.Append(c);
                space=false;
            }
            else space=true;
        }
        return b.ToString();
    }

    private static readonly (string From,string To)[] Names =
    [
        (@"j\.?\s*a\.?\s*r\.?\s*v\.?\s*i\.?\s*s\.?", "Yárvis"),
        ("deyson","Déison"),("dey","Déi"),("visual studio code|vs code|vscode","Víshual Estudio Cód"),
        ("netbeans","Net bíns"),("google chrome","Gúgol Cróm"),("google","Gúgol"),("chrome","Cróm"),
        ("microsoft","Máicrosof"),("windows","Güíndous"),("edge","Édch"),("word","Uórd"),
        ("excel","Eksél"),("powerpoint","Páuer póint"),("sql server","Ese cu ele sérver"),
        ("mysql","Mai ese cu ele"),("workbench","Uórk bench"),("github","Guít jab"),
        ("youtube","Yutúb"),("wifi|wi-fi","Uái fái"),("bluetooth","Blútuz"),("online","on láin"),
        ("offline","of láin"),("hello","jelóu"),("world","uórld"),("thank you","zank iú"),
        ("good morning","gud mórnin"),("whatsapp","guasáp"),("spotify","espotifái"),
        ("pdf","pe de efe"),("ssd","ese ese de"),("cpu","ce pe u"),("ram","ram"),
        ("gb|gib","gigabáits"),("mb|mib","megabáits"),("kb|kib","kilobáits"),("ms","milisegundos"),
        ("ia","i a"),("url","u erre ele"),("usb","u ese be"),("pc","pe ce"),("vs","uve ese")
    ];
    public static string Speakable(string raw)
    {
        var s=raw.Normalize().Replace('’','\'').Replace("…",", ").Replace("—",", ");
        s=Regex.Replace(s,@"https?://([\w.-]+)\S*",m=>m.Groups[1].Value.Replace("."," punto "),RegexOptions.IgnoreCase);
        s=Regex.Replace(s,@"(?<!\d)(\d{1,2})[/.-](\d{1,2})[/.-](\d{4})(?!\d)",m=>
        {
            var parts=m.Groups;
            if(!DateTime.TryParseExact(parts[1].Value+"/"+parts[2].Value+"/"+parts[3].Value,"d/M/yyyy",CultureInfo.InvariantCulture, DateTimeStyles.None,out var dt))return m.Value;
            return Number(dt.Day)+" de "+dt.ToString("MMMM",Culture).ToLower(Culture)+" de "+Number(dt.Year);
        });
        s=Regex.Replace(s,@"\b([01]?\d|2[0-3]):([0-5]\d)(?::([0-5]\d))?\b",m=>
        {
            var h=int.Parse(m.Groups[1].Value);var min=int.Parse(m.Groups[2].Value);
            return (h==1 ? "una":Number(h))+(min==0?" en punto":" y "+Number(min))+
                (m.Groups[3].Success ? " con "+Number(int.Parse(m.Groups[3].Value))+" segundos":"");
        });
        s=Regex.Replace(s,@"(\d)([A-Za-z])","$1 $2");
        s=Regex.Replace(s,@"\b([0-9]+)(?:[.,]([0-9]+))?", m=>
        {
            var digits=m.Groups[1].Value;
            var num= digits.Length>11 || (digits.Length>1 && digits[0]=='0') ? Digits(digits) : Number(long.Parse(digits));
            return num + (m.Groups[2].Success?" coma "+Digits(m.Groups[2].Value):"");
        }).Replace("%"," por ciento").Replace("+"," más ").Replace("@"," arroba ").Replace("&"," y ");
        foreach(var (pat,repl) in Names)
            s=Regex.Replace(s,@"(?<!\p{L})(?:"+pat+@")(?!\p{L})",repl,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return Regex.Replace(Regex.Replace(s,@"[^\p{L}.,!?:;¡¿\s-]"," "),@"\s+"," ").Trim();
    }

    // Segmenta antes de sintetizar. Los cortes forzados prefieren un límite de palabra.
    public static IEnumerable<string> Chunks(string text, int maximum=130)
    {
        var s=Speakable(text);
        while(s.Length>0)
        {
            int len=Math.Min(s.Length,maximum);
            int end=s.IndexOfAny(['.','?','!',';'],0,len);
            if(end>=0) len=end+1;
            else if(s.Length>maximum)
            {
                int i=s.LastIndexOfAny([',',':'],maximum-1,maximum);
                if(i<maximum/3) i=s.LastIndexOf(' ',maximum-1,maximum);
                if(i>0) len=i+1;
            }
            var part=s[..len].Trim(); s=s[len..].TrimStart();
            if(part.Any(char.IsLetter)) yield return part;
        }
    }
}
