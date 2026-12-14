using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Luma;

sealed class Film
{
    public required string Id { get; init; }
    public required string Root { get; init; }
    public required string Path { get; init; }
    public required string Title { get; set; }
    public string Group { get; set; } = "";
    public string Original { get; set; } = "";
    public string EpisodeTitle { get; set; } = "";
    public string EpisodePlot { get; set; } = "";
    public int Season { get; set; }
    public int Episode { get; set; }
    public int? RemoteSeason { get; set; }
    public bool Numbered { get; set; }
    public string ParsedTitle { get; set; } = "";
    public int ParsedYear { get; set; }
    public bool FromNfo { get; set; }
    public bool AutoSeason { get; set; }
    public int Year { get; set; }
    public string Plot { get; set; } = "";
    public string Genres { get; set; } = "";
    public string Cast { get; set; } = "";
    public string Director { get; set; } = "";
    public double Rating { get; set; }
    public string Poster { get; set; } = "";
    public string Back { get; set; } = "";
    public string Still { get; set; } = "";
    public string Tmdb { get; set; } = "";
    public int Bangumi { get; set; }
    public string Source { get; set; } = "";
    public string Stamp { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public long Added { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public long Size { get; set; }
    public int Height { get; set; }
    public int Width { get; set; }
    public string Audio { get; set; } = "";
    public string Range { get; set; } = "";
    public Segment[] Chapters { get; set; } = [];
    public string LocalLogo { get; set; } = "";
    public string Codec { get; set; } = "";
    public double Duration { get; set; }
    public long Retry { get; set; }
    public bool Missing { get; set; }
    public bool Edited { get; set; }
    public bool PosterLocked { get; set; }
}

sealed record Progress(double Position, double Length, bool Watched, long At);

sealed partial class Library : IDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..32];
    public readonly string Cache;
    readonly SqliteConnection db;
    readonly object gate = new();
    string[] offline=[];
    public string[] Offline {get {lock(gate)return offline;}}
    public bool RefreshAvailability()
    {
        var absent=Roots().Where(x=>!Directory.Exists(x)).ToArray();
        lock(gate){if(offline.SequenceEqual(absent))return false;offline=absent;return true;}
    }

    public Library(string home)
    {
        Cache = Directory.CreateDirectory(Path.Combine(home, "artwork")).FullName;
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(home,"library.db"), Pooling = false }.ToString());
        try{
        db.Open();
        Exec("""
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS roots (path TEXT PRIMARY KEY COLLATE NOCASE);
            CREATE TABLE IF NOT EXISTS films (id TEXT PRIMARY KEY, root TEXT, data TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS byroot ON films(root);
            CREATE INDEX IF NOT EXISTS byseries ON films(json_extract(data,'$.group'));
            CREATE TABLE IF NOT EXISTS history (id TEXT PRIMARY KEY, data TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS favorites (id TEXT PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS options (id TEXT PRIMARY KEY, data TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS galleries (id TEXT PRIMARY KEY, data TEXT NOT NULL);
            """);
        }catch{db.Dispose();throw;}
    }

    SqliteCommand Command(string sql, params object[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        for (var n = 0; n < args.Length; n++) cmd.Parameters.AddWithValue("@p"+n, args[n]);
        return cmd;
    }
    void Exec(string sql, params object[] args)
    {
        lock (gate) { using var cmd = Command(sql, args); cmd.ExecuteNonQuery(); }
    }
    List<T> Rows<T>(string sql, Func<SqliteDataReader,T> read, params object[] args)
    {
        lock (gate)
        {
            using var cmd = Command(sql, args);
            using var reader = cmd.ExecuteReader();
            List<T> list = [];
            while(reader.Read()) list.Add(read(reader));
            return list;
        }
    }
    public string Get(string name, string fallback = "") => Rows("SELECT data FROM options WHERE id=@p0", r=>r.GetString(0),name).FirstOrDefault() ?? fallback;
    public void Set(string name, string value) => Exec("INSERT OR REPLACE INTO options VALUES(@p0,@p1)",name,value);
    public void SetKey(string value) => Set("key",string.IsNullOrEmpty(value) ? "" : Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser)));
    public string Key()
    {
        var data = Get("key");
        if(data.Length == 0) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(data),null,DataProtectionScope.CurrentUser)); }
        catch(CryptographicException) { return ""; }
    }
    public List<string> Roots() => Rows("SELECT path FROM roots",r=>r.GetString(0));
    static string SeasonKey(string folder)=>"season:"+Hash(folder.ToUpperInvariant());
    public int? FolderSeason(string folder)=>int.TryParse(Get(SeasonKey(folder)),out var n)?n:null;
    public void SetFolderSeason(string folder,int season)=>Set(SeasonKey(folder),season.ToString());
    public int? AutoSeason(string group)=>int.TryParse(Get("auto-season:"+group),out var n)?n:null;
    public void SetAutoSeason(string group,int season)=>Set("auto-season:"+group,season.ToString());
    public void Add(string root)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        static bool Contains(string a,string b) => (a.TrimEnd('\\')+"\\").StartsWith(b.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
        if (Roots().Any(r => Contains(root,r) || Contains(r,root))) throw new InvalidOperationException("该目录与现有媒体目录重复或重叠");
        Exec("INSERT INTO roots VALUES(@p0)",root);
    }
    public void Remove(string root) => Exec("DELETE FROM roots WHERE path=@p0; DELETE FROM films WHERE root=@p0;", root);
    public void Save(Film film) => Exec("""
        INSERT OR REPLACE INTO films SELECT @p0,@p1,@p2 WHERE EXISTS(SELECT 1 FROM roots WHERE path=@p1)
        """,film.Id,film.Root,JsonSerializer.Serialize(film,Json));
    static Film Read(SqliteDataReader r) => JsonSerializer.Deserialize<Film>(r.GetString(0),Json)!;
    public List<Film> Films() => Rows("SELECT data FROM films",Read);
    public List<Film> Series(string group)=>Rows("SELECT data FROM films WHERE json_extract(data,'$.group')=@p0",Read,group);
    public object PlaybackSnapshot(string id)
    {
        var film=Find(id);
        var group=film?.Group??"";
        return new {
            films=film==null?[]:Series(group),roots=Array.Empty<string>(),offline=Offline,
            history=Rows("SELECT h.id,h.data FROM films f JOIN history h ON h.id=f.id WHERE json_extract(f.data,'$.group')=@p0",
                r=>(r.GetString(0),JsonSerializer.Deserialize<Progress>(r.GetString(1),Json)),group).ToDictionary(x=>x.Item1,x=>x.Item2),
            options=new {motion=Get("motion"),contrast=Get("contrast")}
        };
    }
    public Film? Find(string id) => Rows("SELECT data FROM films WHERE id=@p0", Read,id).FirstOrDefault();
    public void Star(string id,bool yes) => Exec(yes ? "INSERT OR IGNORE INTO favorites VALUES(@p0)" : "DELETE FROM favorites WHERE id=@p0",id);
    public void MergeRename(Film before,Film after)
    {
        lock(gate)
        {
            using var transaction=db.BeginTransaction();
            if(Find(before.Id) is not {Missing:true}||Find(after.Id) is not {Missing:false})return;
            after.Added=Math.Min(before.Added,after.Added);
            if(before.Episode==after.Episode&&(before.Source=="TMDB"||before.Edited)&&after.Tmdb==""&&!after.Edited&&!after.FromNfo)
            {
                after.Edited=before.Edited;
                after.Title=before.Title;after.Original=before.Original;after.Year=before.Year;
                after.Tmdb=before.Tmdb;after.RemoteSeason=before.RemoteSeason;after.Bangumi=before.Bangumi;
                after.Plot=before.Plot;after.Genres=before.Genres;after.Rating=before.Rating;
                after.Cast=before.Cast;after.Director=before.Director;
                after.EpisodeTitle=before.EpisodeTitle;after.EpisodePlot=before.EpisodePlot;
                if(!after.PosterLocked)after.Poster=before.Poster;
                after.Back=before.Back;after.Still=before.Still;after.Source=before.Source;after.Retry=before.Retry;
            }
            if(before.PosterLocked&&!after.PosterLocked){after.PosterLocked=true;after.Poster=before.Poster;}
            Save(after);
            Exec("""
                INSERT INTO history(id,data) SELECT @p1,data FROM history WHERE id=@p0
                ON CONFLICT(id) DO UPDATE SET data=excluded.data
                WHERE json_extract(excluded.data,'$.at')>json_extract(history.data,'$.at');
                DELETE FROM history WHERE id=@p0;
                DELETE FROM films WHERE id=@p0;
                """,before.Id,after.Id);
            Regroup(before.Group,after.Group);
            transaction.Commit();
        }
    }
    public void Regroup(string previous,string current)
    {
        if(previous==current)return;
        Exec("""
            INSERT OR IGNORE INTO favorites SELECT @p1 FROM favorites WHERE id=@p0;
            DELETE FROM favorites WHERE id=@p0 AND NOT EXISTS(SELECT 1 FROM films WHERE json_extract(data,'$.group')=@p0);
            """,previous,current);
    }
    public Progress? Last(string id) => Rows("SELECT data FROM history WHERE id=@p0",r=>JsonSerializer.Deserialize<Progress>(r.GetString(0),Json),id).FirstOrDefault();
    public void Record(string id,double seconds,double duration,bool watched)
    {
        var progress = new Progress(Math.Max(0,seconds),duration,watched,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        Exec("INSERT OR REPLACE INTO history VALUES(@p0,@p1)", id, JsonSerializer.Serialize(progress,Json));
    }
    public void Forget(string id) => Exec("DELETE FROM history WHERE id=@p0",id);
    public Gallery? Album(string id)=>Rows("SELECT data FROM galleries WHERE id=@p0",r=>JsonSerializer.Deserialize<Gallery>(r.GetString(0),Json),id).FirstOrDefault();
    public void Save(string id,Gallery album)=>Exec("INSERT OR REPLACE INTO galleries VALUES(@p0,@p1)",id,JsonSerializer.Serialize(album,Json));
    public object Snapshot() => new
    {
        galleries = Rows("SELECT id,data FROM galleries",r=>(r.GetString(0),JsonSerializer.Deserialize<Gallery>(r.GetString(1),Json))).ToDictionary(x=>x.Item1,x=>x.Item2),
        films = Films(), roots = Roots(), offline=Offline, favorites = Rows("SELECT id FROM favorites",r=>r.GetString(0)),
        history = Rows("SELECT id,data FROM history",r=>(r.GetString(0),JsonSerializer.Deserialize<Progress>(r.GetString(1),Json)))
            .ToDictionary(x=>x.Item1,x=>x.Item2),
        options = Rows("SELECT id,data FROM options WHERE id!='key'",r=>(r.GetString(0),r.GetString(1))).ToDictionary(x=>x.Item1,x=>x.Item2),
        hasKey = Key().Length > 0
    };
    public void Dispose() { lock(gate) db.Dispose(); }
}
