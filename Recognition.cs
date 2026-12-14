using System.Text;
using System.Text.RegularExpressions;
namespace Luma;

sealed partial class Scanner
{
    const string Chinese=@"[零〇一二三四五六七八九十两]{1,3}";
    static readonly Regex Episode=new($@"(?ix)
        (?: s(?<s>\d{{1,3}})[.\s_-]*e | (?<![a-z0-9])(?<s>\d{{1,2}})x | (?<![a-z0-9])ep?(?!\s*(?:19|20)\d\d) )\s*(?<e>\d{{1,4}})(?![\dp])
        | (?:第\s*(?<s>{Chinese}|\d{{1,3}})\s*季[.\s_-]*第?|第(?=\s*(?:{Chinese}|\d{{1,4}})\s*[集话話]))\s*(?<e>{Chinese}|\d{{1,4}})(?!\d)");
    static readonly Regex Season=new($@"(?i)(?:(?<![a-z0-9])(?:season[. _-]*|s)(?<n>\d{{1,3}})|第\s*(?<n>{Chinese}|\d{{1,3}})\s*季)$");
    static readonly Regex Year=new(@"(?<!\d)(?:19|20)\d\d(?!\d)");
    static readonly Regex Noise=new(@"(?i)(?<![a-z0-9])(?:3840x2160|1920x1080|2160p|1080[pi]|720p|480p|[48]k|uhd|blu[ -]?ray|bdrip|web[ -]?(?:dl|rip)|remux|aac|[xh] ?26[45]|hdr(?:10)?|hevc|dvdrip|国语配音|汉语普通话音轨|中英双字)(?![a-z0-9]).*");
    static readonly Regex Generic=new(@"(?i)^(?:movies?|videos?|films?|downloads?|media|tv(?: shows?)?|series|影视|电影|动画|电视剧|剧集|视频|下载|合集|新建文件夹|国产剧|欧美剧|华语电影|动作|科幻|喜剧|剧情|高清|4k|1080p|\d+)$");
    static readonly Regex Weak=new(@"(?i)^(?:[a-z]|video|movie|main|film|正片|完整版|高清|[a-f0-9]{20,})$");
    static readonly Regex Ordinal=new(@"(?:^|[\s\[【(\-~#])(?<n>\d{1,3})$");
    // Resource separators after a number include CJK strokes and surrogate pairs.
    static readonly Regex NumberTail=new(@"(?<=\d)(?:[\s\p{P}\p{S}\p{Cf}丨〡]|[\uD800-\uDBFF][\uDC00-\uDFFF])+$");
    static int Number(string value)
    {
        if(int.TryParse(value,out var n))return n;
        if(value=="")return 0;
        static int Digit(char c)=>"零一二三四五六七八九".IndexOf(c switch{'两'=>'二','〇'=>'零',_=>c});
        var tens=value.IndexOf('十');
        if(tens<0)return value.Aggregate(0,(v,c)=>v*10+Digit(c));
        return (tens==0?1:Digit(value[0]))*10+(tens==value.Length-1?0:Digit(value[^1]));
    }
    static string Clean(string text)
    {
        var s=TitleMatch.Clean(text).Normalize(NormalizationForm.FormKC).Replace('_',' ').Replace('.',' ');
        if(text.Contains('：'))s=s.Replace(':','：');
        s=Regex.Replace(s,@"^(?:\[[^\]]{1,40}\]|【[^】]{1,40}】)\s*(?=[\p{L}])",m=>m.Value.Any(char.IsLetter)?"":m.Value);
        s=NumberTail.Replace(Noise.Replace(s,""),"");
        return Regex.Replace(s,@"\s+"," ").Trim(' ','-','~','@','!','+','·','•','—','#','[',']','【','】');
    }
    static (string title,int year) SplitTitle(string text)
    {
        var date=Year.Matches(text).LastOrDefault(m=>m.Index>0 && text[..m.Index].Any(char.IsLetterOrDigit));
        var title=(date==null?text:text[..date.Index]).Trim(' ','-','[',']','(',')','【','】','《','》');
        // Remove isolated index initials only with a separator; preserve A计划, 阿Q正传 and 头文字D.
        title=TitleMatch.Clean(title);
        return (title,date==null?0:int.Parse(date.Value));
    }
    static (string prefix,int number,bool padded) Sequence(string clean)
    {
        var m=Ordinal.Match(clean);
        if(!m.Success)return ("",0,false);
        var prefix=clean[..m.Index].Trim(' ','-','[','【','(');
        if(prefix.Length>0&&!prefix.Any(char.IsLetter))return ("",0,false);
        var digits=m.Groups["n"].Value;
        return (prefix,Number(digits),digits.StartsWith('0'));
    }
    // Each prefix needs independent evidence; e.g. a numbered show does not make every sequel an episode.
    internal static HashSet<string> SeriesPrefixes(IEnumerable<string> paths)
    {
        var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sequences=paths.Select(p=>Sequence(Clean(Path.GetFileNameWithoutExtension(p)))).Where(x=>x.number>0);
        foreach(var group in sequences.GroupBy(x=>x.prefix,StringComparer.OrdinalIgnoreCase))
        {
            var numbers=group.Select(x=>x.number).ToHashSet();
            if(!group.Any(x=>x.padded) && (group.Key!=""&&numbers.Min()<10||numbers.Min()>=100&&numbers.Count<3))continue;
            if(numbers.Any(n=>numbers.Contains(n+1))||numbers.Count>=3&&numbers.Max()-numbers.Min()<=numbers.Count*4)
                result.Add(group.Key);
        }
        return result;
    }
    internal static bool NumberedSeries(IEnumerable<string> paths)=>SeriesPrefixes(paths).Count>0;
    public static Film Parse(string root,string path,bool numbered=false,int? folderSeason=null,bool single=true,HashSet<string>? prefixes=null,bool movieHint=false)
    {
        var folder=Path.GetDirectoryName(path)!;
        var directory=Clean(Path.GetFileName(folder));
        var parent=Season.Match(directory);
        var seriesDir=parent.Success?Path.GetDirectoryName(folder)??folder:folder;
        var dir=parent.Success?(parent.Index==0?Clean(Path.GetFileName(seriesDir)):directory[..parent.Index]):directory;
        var folderInfo=SplitTitle(dir);
        var raw=Path.GetFileNameWithoutExtension(path);
        var name=Clean(raw);
        var episode=Episode.Match(name);
        var ep=Number(episode.Groups["e"].Value);
        var seq=Sequence(name);
        var useDirectory=single&&folderInfo.title.Length>1&&!Generic.IsMatch(folderInfo.title);
        // A single padded index in a dedicated folder does not need a second file to prove a sequence.
        var standalone=useDirectory&&!movieHint&&seq.number>0&&
            (seq.prefix==""||TitleMatch.Key(seq.prefix)==TitleMatch.Key(folderInfo.title))&&
            (seq.padded||seq.prefix==""&&seq.number<100&&Noise.IsMatch(raw.Normalize(NormalizationForm.FormKC).Replace('_',' ')));
        var inferred=!episode.Success&&(numbered||parent.Success||folderSeason.HasValue||prefixes?.Contains(seq.prefix)==true||standalone);
        if(inferred)ep=seq.number;
        if(!episode.Success && parent.Success && ep==0)ep=Number(Regex.Match(name,@"^\d{1,3}(?!\d)").Value);
        var stem=ep==0?name:episode.Success?name[..episode.Index]:seq.prefix;
        var fromFolder=ep>0&&(parent.Success||!stem.Any(char.IsLetterOrDigit));
        var fileInfo=SplitTitle(stem);
        var title=fileInfo.title;
        var year=fileInfo.year;
        if(fromFolder||ep==0&&useDirectory&&(Weak.IsMatch(title)||title.Length==0||Regex.IsMatch(title,@"^0\d{1,2}$")))
        {
            title=folderInfo.title;
            if(folderInfo.year>0)year=folderInfo.year;
        }
        else if(year==0&&title.Equals(folderInfo.title,StringComparison.OrdinalIgnoreCase))year=folderInfo.year;
        var groupYear=year;
        if(ep>0 && year==0 && episode.Success)
            year=Number(Year.Match(name[(episode.Index+episode.Length)..]).Value);
        if(title.Length==0)title=raw;
        var id=Library.Hash(path.ToUpperInvariant());
        var season=episode.Groups["s"].Success?Number(episode.Groups["s"].Value):parent.Success?Number(parent.Groups["n"].Value):ep>0?folderSeason??1:1;
        return new Film {Id=id,Root=root,Path=path,Title=title,ParsedTitle=title,Year=year,ParsedYear=year,Episode=ep,
            Numbered=ep>0&&!episode.Success&&!parent.Success,Season=season,
            Group=ep==0?id:Library.Hash((seriesDir+"|"+title+"|"+(groupYear==0?"":groupYear.ToString())).ToUpperInvariant())};
    }
}
