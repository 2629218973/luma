using System.Globalization;
using System.Xml;
using System.Xml.Linq;
namespace Luma;

sealed partial class Scanner
{
    static bool IsMovieNfo(string path)
    {
        if(!File.Exists(path))return false;
        try
        {
            using var file=File.OpenRead(path);
            using var reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2_000_000});
            return reader.MoveToContent()==XmlNodeType.Element&&reader.LocalName=="movie";
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or XmlException){return false;}
    }
    public string CacheFile(string path)
    {
        var info=new FileInfo(path);
        if(info.Length is <=0 or > 24000000) return "";
        var name=Library.Hash(path+info.LastWriteTimeUtc.Ticks)+info.Extension;
        var dest=Path.Combine(db.Cache,name);
        if(!File.Exists(dest)) File.Copy(path,dest);
        return "https://art.local/"+name;
    }
    static void ReadNfo(Film f,string path,bool single)
    {
        if(!File.Exists(path)) return;
        try
        {
            using var file=File.OpenRead(path);
            using var reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2_000_000});
            var doc=XElement.Load(reader);
            string Read(string tag,string fallback="") => doc.Element(tag)?.Value.Trim() is {Length:>0} val?val:fallback;
            f.Source="NFO";
            f.FromNfo=true;
            if(single) { f.EpisodePlot=Read("plot"); f.EpisodeTitle=Read("title"); return; }
            f.Title=Read("title",f.Title);
            f.Original=Read("originaltitle",f.Original);
            if(int.TryParse(Read("year"),out var year)) f.Year=year;
            f.Plot=Read("plot",Read("outline",f.Plot));
            f.Director=Read("director",f.Director);
            f.Tmdb=Read("tmdbid",doc.Elements("uniqueid").FirstOrDefault(x=>(string?)x.Attribute("type")=="tmdb")?.Value ?? f.Tmdb);
            var actors=string.Join("、",doc.Elements("actor").Select(a=>a.Element("name")?.Value).OfType<string>().Take(30));
            if(actors.Length>0) f.Cast=actors;
            var genres=string.Join("、",doc.Elements("genre").Select(x=>x.Value));
            if(genres.Length>0) f.Genres=genres;
            var rating=doc.Element("ratings")?.Elements("rating").OrderByDescending(r=>(string?)r.Attribute("default")=="true").FirstOrDefault();
            var max=double.TryParse((string?)rating?.Attribute("max"),CultureInfo.InvariantCulture,out var m)&&m>0?m:10;
            if(double.TryParse((string?)rating?.Element("value")??Read("rating"),CultureInfo.InvariantCulture,out var score)&&score>0&&score<=max) f.Rating=score/max*10;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or XmlException) { }
    }
}
