using System.Security.Cryptography;
namespace Luma;

sealed partial class Scanner(Library db, Action<string,int,int> report)
{
    static readonly HashSet<string> Video = new(".mp4 .mkv .mov .avi .ts .m2ts .webm .mpg .mpeg .m4v .wmv .flv .rmvb .vob .mts .ogv .3gp .mxf".Split(' '),StringComparer.OrdinalIgnoreCase);
    static readonly EnumerationOptions Options = new() {RecurseSubdirectories=true, IgnoreInaccessible=true, AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System};
    internal static bool IsVideo(string path)=>Video.Contains(Path.GetExtension(path));
    public bool Pending { get; private set; }
    public bool Changed { get; private set; }
    static readonly string[] Partial=[".aria2",".part",".crdownload",".download",".bc!",".!qB",".td",".tmp"];
    static bool Incomplete(string path)=>Partial.Any(s=>File.Exists(path+s)||Path.GetFileNameWithoutExtension(path).EndsWith(s,StringComparison.OrdinalIgnoreCase));

    // Bounded reads even on UHD files. This is a move hint, never a reason to delete a copy.
    internal static string Fingerprint(FileStream input)
    {
        const int block=65536;
        var buffer=new byte[block];
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(input.Length));
        for(int i=0;i<5;i++)
        {
            input.Position=Math.Max(0,input.Length-block)*i/4;
            var bytes=buffer.AsSpan(0,(int)Math.Min(block,input.Length));
            input.ReadExactly(bytes);hash.AppendData(bytes);
            if(input.Length<=block)break;
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public async Task<int> Run(CancellationToken ct)
    {
        var skipped=0;
        Pending=Changed=false;
        Changed=db.RefreshAvailability();
        var available=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var existing=db.Films().ToDictionary(x=>x.Id);
        var legacy=existing.Values.Where(x=>x.Fingerprint=="").Select(x=>x.Id).ToHashSet();
        var added=new HashSet<string>();
        var paths=new List<(string root,string path)>();
        foreach(var root in db.Roots())
        {
            try
            {
                if(!Directory.Exists(root))continue;
                foreach(var file in Directory.EnumerateFiles(root,"*",Options))
                {
                    ct.ThrowIfCancellationRequested();
                    if(IsVideo(file)&&!Incomplete(file))paths.Add((root,file));
                }
                available.Add(root);
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { skipped++; }
        }
        var count=0;
        var inferred=new Dictionary<string,int?>();
        foreach(var files in paths.GroupBy(x=>Path.GetDirectoryName(x.path)!,StringComparer.OrdinalIgnoreCase))
        {
        var folderSeason=db.FolderSeason(files.Key);
        var prefixes=SeriesPrefixes(files.Select(x=>x.path));
        var numbered=File.Exists(Path.Combine(files.Key,"tvshow.nfo"));
        var single=files.Count()==1;
        foreach(var (root,path) in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(path);
                existing.Remove(Library.Hash(path.ToUpperInvariant()),out var old);
                if(info.Length==0)continue;
                var size=info.Length;var written=info.LastWriteTimeUtc;
                var previousGroup=old?.Group;
                var folder=info.Directory!;
                var stem=Path.Combine(folder.FullName,Path.GetFileNameWithoutExtension(path));
                var sidecar=stem+".nfo";
                var movieHint=single && (File.Exists(Path.Combine(folder.FullName,"movie.nfo"))||
                    old is { Episode:0,Edited:true } or { Episode:0,FromNfo:true }||IsMovieNfo(sidecar));
                var f = Parse(root,path,numbered||old?.Numbered==true,folderSeason,single,prefixes,movieHint);
                f.AutoSeason=f.Numbered && folderSeason==null;
                if(f.AutoSeason)
                {
                    if(!inferred.TryGetValue(f.Group,out var picked))inferred[f.Group]=picked=db.AutoSeason(f.Group);
                    if(picked.HasValue){f.Season=picked.Value;f.AutoSeason=false;}
                }
                var dir=f.Episode>0 && Season.Match(folder.Name) is {Success:true,Index:0} && !folder.FullName.Equals(root,StringComparison.OrdinalIgnoreCase) ? folder.Parent!.FullName : folder.FullName;
                var nfo=Path.Combine(dir,f.Episode>0?"tvshow.nfo":"movie.nfo");
                string? Image(params string[] names) => names.SelectMany(name=>new[]{".jpg",".jpeg",".png",".webp"}.Select(ext=>name+ext)).FirstOrDefault(File.Exists);
                var poster=Image(stem+"-poster",Path.Combine(dir,"poster"),Path.Combine(dir,"folder")) ?? (f.Episode==0?Image(stem):null);
                var back=Image(stem+"-fanart",Path.Combine(dir,"fanart"),Path.Combine(dir,"backdrop"));
                var logo=Image(stem+"-clearlogo",Path.Combine(dir,"clearlogo"),Path.Combine(dir,"logo"));
                var thumb=f.Episode>0?Image(stem+"-thumb",stem):null;
                f.Size=info.Length;
                f.Stamp=Library.Hash(f.Size+":"+string.Join(':',new[]{path,nfo,sidecar,poster,back,thumb,logo}.OfType<string>().Select(x=>File.GetLastWriteTimeUtc(x).Ticks)));
                var needSample=old==null||old.Stamp!=f.Stamp||old.Fingerprint=="";
                if(needSample)
                {
                    using var input=OpenStable(path);
                    if(input==null){Pending=true;continue;}
                    f.Fingerprint=Fingerprint(input);
                }
                var inspect=true;
                if(old!=null)
                {
                    inspect=old.Stamp!=f.Stamp || old.Duration<=0 || old.Width==0 && old.Height>0;
                    var local=old.Edited||old.FromNfo||old.Source=="NFO"||File.Exists(nfo)||File.Exists(sidecar);
                    // A translated TMDB title isn't evidence of a path change. Older records have no parse snapshot.
                    var renamed=!local && (old.ParsedTitle.Length>0
                        ? old.ParsedTitle!=f.Title||old.ParsedYear!=f.Year
                        : old.Title!=f.Title && (old.Tmdb==""||Weak.IsMatch(old.Title)||old.Group!=f.Group));
                    var changed=renamed||old.Episode!=f.Episode||old.Season!=f.Season||old.Group!=f.Group;
                    var migrate=old.ParsedTitle==""||old.AutoSeason!=f.AutoSeason;
                    old.ParsedTitle=f.Title;old.ParsedYear=f.Year;old.AutoSeason=f.AutoSeason;
                    old.FromNfo|=old.Source=="NFO";
                    if(!inspect && !changed && old.Numbered==f.Numbered)
                    {
                        if(needSample)old.Fingerprint=f.Fingerprint;
                        if(old.Missing||migrate) { old.Missing=false; db.Save(old);Changed=true; }
                        else if(needSample)db.Save(old);
                        continue;
                    }
                    if(changed)
                    {
                        if(!local && (renamed||old.Episode==0 || f.Episode==0))
                        {
                            old.Tmdb=old.Original="";old.Bangumi=0;
                            old.Title=f.Title;old.Year=f.Year;old.Rating=0;
                            old.Plot=old.Genres=old.Cast=old.Director="";
                            if(!old.PosterLocked)old.Poster="";
                            old.Back="";
                        }
                        if(!old.Edited||old.Episode!=f.Episode)old.RemoteSeason=null;
                        old.EpisodePlot=old.EpisodeTitle="";
                        old.Retry=0;old.Source=old.Edited?"本地编辑":"";
                        old.Group=f.Group;old.Episode=f.Episode;old.Season=f.Season;
                        var still=old.Id+old.Stamp+".jpg";
                        old.Still=File.Exists(Path.Combine(db.Cache,still))?"https://art.local/"+still:"";
                        inspect|=old.Still.Length==0;
                    }
                    if(needSample)old.Fingerprint=f.Fingerprint;
                    old.Numbered=f.Numbered;old.Size=f.Size;old.Stamp=f.Stamp;old.Missing=false;f=old;
                }
                report("扫描中",count,paths.Count);
                if(!f.Edited)
                {
                    ReadNfo(f,nfo,false);
                    ReadNfo(f,sidecar,f.Episode>0);
                }
                if(poster!=null&&!f.PosterLocked) f.Poster=CacheFile(poster);
                if(back!=null) f.Back=CacheFile(back);
                if(thumb!=null) f.Still=CacheFile(thumb);
                f.LocalLogo=logo!=null?CacheFile(logo):"";
                if(inspect)await Inspect(f,ct);
                using var check=needSample?OpenStable(path):null;
                if(needSample&&check==null){Pending=true;continue;}
                info.Refresh();
                if(!info.Exists||info.Length!=size||written!=info.LastWriteTimeUtc||Incomplete(path)){Pending=true;continue;}
                if(old==null&&f.Width==0){skipped++;continue;}
                db.Save(f);
                if(old==null)added.Add(f.Id);
                Changed=true;
                if(old!=null)db.Regroup(previousGroup!,f.Group);
                if(count%25==24) report("更新片库",count+1,paths.Count);
            }
            catch(Exception e) when(e is UnauthorizedAccessException or IOException or ArgumentException) { skipped++; }
            finally { count++; }
        }
        }
        ct.ThrowIfCancellationRequested();
        available.RemoveWhere(root=>!Directory.Exists(root));
        foreach(var f in existing.Values.Where(f=>!f.Missing&&available.Contains(f.Root)&&!File.Exists(f.Path))) { f.Missing=true; db.Save(f); Changed=true; }
        Changed|=db.RefreshAvailability();
        if(existing.Count>0)ReconcileRenamedFolders(added,legacy,ct);
        return skipped;
    }

    static FileStream? OpenStable(string path)
    {
        try{return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);}
        catch(IOException e) when((e.HResult&65535) is 32 or 33){return null;}
    }

    void ReconcileRenamedFolders(HashSet<string> added,HashSet<string> legacy,CancellationToken ct)
    {
        var candidates=db.Films().Where(x=>x.Fingerprint!="").GroupBy(x=>(x.Root,x.Size,x.Fingerprint));
        foreach(var pair in candidates)
        {
            ct.ThrowIfCancellationRequested();
            if(pair.Count()!=2||pair.Count(x=>x.Missing)!=1)continue;
            var old=pair.Single(x=>x.Missing);var current=pair.Single(x=>!x.Missing);
            if(!added.Contains(current.Id)||old.Season!=current.Season||old.Episode!=current.Episode||Math.Abs(old.Duration-current.Duration)>.1||
                current.Edited||current.FromNfo||File.Exists(old.Path)||!File.Exists(current.Path)||
                old.Tmdb!=""&&current.Tmdb!=""&&old.Tmdb!=current.Tmdb)continue;
            db.MergeRename(old,current);Changed=true;
        }
        // Never merge by title alone: even identically named episodes can be different cuts.
        var pairs=db.Films().Where(f=>f.Size>0&&f.Duration>0&&f.Stamp.Length>0)
            .GroupBy(f=>(f.Root,f.Size,f.Stamp,f.Duration,Name:Path.GetFileName(f.Path).ToUpperInvariant()));
        foreach(var pair in pairs)
        {
            ct.ThrowIfCancellationRequested();
            if(pair.Count()!=2||pair.Count(f=>f.Missing)!=1)continue;
            var old=pair.First(f=>f.Missing);
            var current=pair.First(f=>!f.Missing);
            if(!legacy.Contains(old.Id)&&!legacy.Contains(current.Id))continue;
            if(old.Fingerprint!=""&&current.Fingerprint!=""&&old.Fingerprint!=current.Fingerprint)continue;
            if(current.Episode==0||old.Edited||old.FromNfo||old.PosterLocked||old.Episode!=0&&old.Episode!=current.Episode)continue;
            var before=Path.GetDirectoryName(old.Path)!;
            var after=Path.GetDirectoryName(current.Path)!;
            if(!string.Equals(Path.GetDirectoryName(before),Path.GetDirectoryName(after),StringComparison.OrdinalIgnoreCase)||
                Directory.Exists(before)||!File.Exists(current.Path))continue;
            var a=SplitTitle(Clean(Path.GetFileName(before)));
            var b=SplitTitle(Clean(Path.GetFileName(after)));
            if(a.title.Length<2||Generic.IsMatch(a.title)||TitleMatch.Key(a.title)!=TitleMatch.Key(b.title)||
                a.year!=0&&b.year!=0&&a.year!=b.year)continue;
            if(old.Episode>0&&old.Season!=current.Season)continue;
            if(old.Tmdb!=""&&current.Tmdb!=""&&old.Tmdb!=current.Tmdb)continue;
            db.MergeRename(old,current);Changed=true;
        }
    }
}
