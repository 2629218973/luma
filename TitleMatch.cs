using System.Text;
using System.Text.RegularExpressions;
namespace Luma;

static class TitleMatch
{
    const string Han=@"[\u3400-\u9fff]";
    // Vertical strokes can be Unicode letters or numbers, not just punctuation.
    const string Divider=@"[丨〡|￨‖︱∣︳⎜︙¦\u2500-\u257f\u2600-\u26ff\u2700-\u27bf\u25a0-\u25ff※#~@*]";
    static readonly Regex Index=new($@"^[A-Za-z](?:\s|{Divider}|-)+(?={Han})");
    static readonly Regex Insert=new($@"(?<={Han})\s*{Divider}+(?:\s*[a-zA-Z])?\s*(?={Han})");
    static readonly Regex Invisible=new(@"[\p{Cf}\ufe00-\ufe0f]");
    public static string Clean(string title)
    {
        var text=Invisible.Replace(title,"");
        text=Index.Replace(text,"");
        return Insert.Replace(text,"");
    }

    public static string Key(string text)=>Regex.Replace(Clean(text.Normalize(NormalizationForm.FormKC)).ToLowerInvariant(),@"[^\p{L}\p{N}]","");

    public static IEnumerable<string> Alternatives(string title)
    {
        var clean=Clean(title);
        if(!Regex.IsMatch(clean,Han))yield break;
        var compact=Key(clean);
        if(compact.Length>=2 && compact!=title)yield return compact;
        var untagged=Regex.Replace(clean,@"(?:\s*[\[【(](?:全?\d+集|完结|更新至\d+集|国语|中字|高清|无水印|纯享版|动画版|完整版|独播)[\]】)])+$","").Trim();
        if(untagged.Length>=2 && untagged!=clean)yield return untagged;
        var separated=Regex.Replace(clean,$@"(?<={Han})[\s\p{{S}}\p{{P}}]+[a-zA-Z][\s\p{{S}}\p{{P}}]*(?={Han})","");
        if(separated!=clean&&separated!=compact && separated.Length>=2)yield return separated;
    }

    // A single edit is tentative evidence only. Never drop a digit or guess a short title.
    public static bool Near(string a,string b)
    {
        if(a==b||Math.Min(a.Length,b.Length)<5||Math.Abs(a.Length-b.Length)>1||
            !a.Where(char.IsDigit).SequenceEqual(b.Where(char.IsDigit)))return false;
        if(a.Length>b.Length)(a,b)=(b,a);
        int i=0;
        while(i<a.Length&&a[i]==b[i])i++;
        if(i==a.Length)return true;
        if(a.AsSpan(i+(a.Length==b.Length?1:0)).SequenceEqual(b.AsSpan(i+1)))return true;
        return a.Length==b.Length && i+1<a.Length && a[i]==b[i+1] && a[i+1]==b[i] && a.AsSpan(i+2).SequenceEqual(b.AsSpan(i+2));
    }
}
