using System.Text;
using System.Text.RegularExpressions;

namespace Jarvis;

// Conversión grafema-fonema española para las tablas IPA de Kokoro y VITS.
// La acentuación se calcula sobre núcleos vocálicos, incluidos los hiatos con tilde.
public static class Phonetics
{
    static readonly HashSet<string> WeakWords = new("el la los las un una unos unas de a en al del con por para y o e u mi tu su mis tus sus que se me te le les nos lo si sin es has he hay".Split());
    static readonly Dictionary<string,string> Exceptions = new()
    {
        ["yárvis"]="ʝˈaɾβis",["déison"]="dˈejson",["déi"]="dˈej",["méxico"]="mˈexiko",
        ["güíndous"]="wˈindows",["uórd"]="wˈoɾd",["édch"]="ˈeʤ",["gúgol"]="ɡˈuɣol",
        ["cróm"]="kɾˈom",["internet"]="inteɾnˈet",["hardware"]="xˈaɾdweɾ",["software"]="sˈoftweɾ",
        ["wi"]="wˈi",["ui"]="u ˈi",["guitarra"]="ɡitˈara",["muy"]="mˈuj",
        ["guít"]="ɡˈit",["yutúb"]="ʝutˈub",["eksél"]="eksˈel",["víshual"]="bˈiʃwal",
        ["uái"]="wˈaj",["fái"]="fˈaj",["uórk"]="wˈoɾk",["mai"]="mˈaj",["bench"]="bˈenʧ"
    };
    static bool IsVowel(char c) => "aeiouáéíóúü".Contains(c);
    static bool IsWeak(char c) => "iuü".Contains(c);
    static char Plain(char c) => c switch { 'á'=>'a','é'=>'e','í'=>'i','ó'=>'o','ú' or 'ü'=>'u',_=>c };
    static bool Joins(char a, char b) => a!=b && !"íú".Contains(a) && !"íú".Contains(b) && (IsWeak(a)||IsWeak(b));

    static string Word(string word, bool spain, char preceding)
    {
        if(Exceptions.TryGetValue(word,out var exception)) return exception;
        if(word=="y") return "i";
        if(word.EndsWith('y') && word.Length>1) word=word[..^1]+"i";
        word=word.Replace("qué","ké").Replace("quí","kí").Replace("que","ke").Replace("qui","ki")
            .Replace("gue","Ge").Replace("gui","Gi").Replace("gué","Gé").Replace("guí","Gí")
            .Replace("ll","Y").Replace("rr","R").Replace("ch","C").Replace("sh","S")
            .Replace("v","b").Replace("h","");
        var w=" "+word+" ";
        var nuclei=new List<int>();
        int accent=-1;
        for(int i=1;i<w.Length-1;++i)
        {
            if(!IsVowel(w[i]))continue;
            if("áéíóú".Contains(w[i])) accent=i;
            if(nuclei.Count>0 && Joins(w[i-1],w[i]) && nuclei[^1]>=i-2)
            {
                if(IsWeak(w[nuclei[^1]]))nuclei[^1]=i;
            }
            else nuclei.Add(i);
        }
        if(accent<0 && nuclei.Count>0 && !WeakWords.Contains(word))
            accent = nuclei[nuclei.Count>1 && (IsVowel(w[^2])||w[^2] is 'n' or 's') ? nuclei.Count-2 : nuclei.Count-1];
        var r=new StringBuilder();
        for(int i=1;i<w.Length-1;++i)
        {
            var c=w[i]; var prev=i==1 ? preceding : w[i-1]; var next=Plain(w[i+1]);
            var soft= next is 'e' or 'i'; var stop=prev is ' ' or 'n' or 'm';
            if(i==accent)r.Append('ˈ');
            if(IsVowel(c))
            {
                if(!nuclei.Contains(i) && IsWeak(c)) r.Append(c=='i'?'j':'w');
                else r.Append(Plain(c));
                continue;
            }
            r.Append(c switch
            {
                'b'=> stop?"b":"β", 'c'=> soft?(spain?"θ":"s"):"k", 'C'=>"ʧ",
                'd'=> stop || prev=='l'?"d":"ð", 'g' when soft=>"x", 'G' or 'g'=>stop?"ɡ":"ɣ",
                'j'=>"x", 'k' or 'q'=>"k", 'n' when "gkGq".Contains(next) || next=='c' && !isSoft(w,i+2)=>"ŋ",
                'n' when next=='b'||next=='p'=>"m", 'ñ'=>"ɲ", 'r'=> i==1 || "nls".Contains(prev)?"r":"ɾ",
                'R'=>"r", 'y' or 'Y'=>"ʝ", 'S'=>"ʃ", 'w'=>"w", 'x'=> i==1?"s":"ks",
                'z'=>spain?"θ":"s", 't' or 'p' or 'l' or 's' or 'm' or 'n' or 'f'=>c.ToString(),
                _=>""
            });
        }
        return r.ToString();
        static bool isSoft(string s,int i)=> i<s.Length && "eiéí".Contains(s[i]);
    }

    public static string Ipa(string text,bool spain=false)
    {
        var r=new StringBuilder(); char prev=' ';
        foreach(Match token in Regex.Matches(text.ToLowerInvariant(),@"[a-záéíóúüñ]+|[.,!?;:]"))
        {
            var part=token.Value;
            if(!char.IsLetter(part[0]))
            {
                if(r.Length>0)r.Append(part switch{":" or ";"=>",",_=>part});
                prev=' ';
            }
            else
            {
                if(r.Length>0) r.Append(' ');
                r.Append(Word(part,spain,prev));
                prev=part[^1];
            }
        }
        if(r.Length>0 && !".,!?".Contains(r[^1]))r.Append('.');
        return r.ToString();
    }
}
