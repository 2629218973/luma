using Luma;
using System.Net;
using System.Text.Json;

static class Scenarios
{
    sealed class Service:HttpMessageHandler
    {
        public bool Offline;
        public int Calls;
        public int Searches;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            if(Offline)throw new HttpRequestException(HttpRequestError.NameResolutionError);
            var uri=request.RequestUri!;
            if(uri.AbsolutePath.Contains("/search/"))Searches++;
            var result=uri.AbsolutePath switch
            {
                "/3/search/movie"=>"""{"results":[{"title":"长夜","release_date":"2024-01-01","id":1},{"title":"长夜","release_date":"2024-04-01","id":2}]}""",
                "/3/movie/1"=>"""{"id":1,"title":"长夜","runtime":20}""",
                "/3/movie/2"=>"""{"id":2,"title":"长夜","runtime":120,"overview":"正片"}""",
                "/3/search/tv"=>"""{"results":[{"name":"山河","first_air_date":"2024-01-01","id":3}]}""",
                "/3/tv/3"=>"""{"id":3,"name":"山河","first_air_date":"2024-01-01","seasons":[{"season_number":1,"episode_count":2},{"season_number":2,"episode_count":3}]}""",
                "/3/tv/3/season/1"=>"""{"episodes":[{"episode_number":1,"name":"旧一"},{"episode_number":2,"name":"旧二"}]}""",
                "/3/tv/3/season/2"=>"""{"episodes":[{"episode_number":1,"name":"新一"},{"episode_number":2,"name":"新二"},{"episode_number":3,"name":"新三"}]}""",
                _=>"{}"
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(result)});
        }
    }
    public static async Task Run(Action<bool,string> check)
    {
        var temp=Directory.CreateTempSubdirectory("Luma-Case-");
        try
        {
            using var db=new Library(temp.FullName);
            var root=Directory.CreateDirectory(Path.Combine(temp.FullName,"片库")).FullName;
            db.Add(root);
            var handler=new Service();
            using var http=new HttpClient(handler);
            Task<string> Sync(bool force=false)=>new Metadata(db,(_,_,_)=>{},http).Run(force,default);
            var scanner=new Scanner(db,(_,_,_)=>{});
            Film Add(string name,double duration=0)
            {
                var path=Path.Combine(root,name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path,[0]);
                var f=Scanner.Parse(root,path);
                f.Duration=duration;
                f.Stamp=Library.Hash("1:"+string.Join(':',new[]{path,"no.nfo","no.nfo"}.Select(x=>File.GetLastWriteTimeUtc(x).Ticks)));
                f.Still="https://art.local/fixture.jpg";
                File.WriteAllBytes(Path.Combine(db.Cache,f.Id+f.Stamp+".jpg"),[1]);
                db.Save(f);
                return f;
            }
            var film=Add(@"长夜\C-2024-2160p.mkv",7200);
            film.ParsedTitle="";film.ParsedYear=0;film.Title="C";film.Retry=long.MaxValue;
            db.Save(film);
            await scanner.Run(default);
            check(db.Find(film.Id) is {Title:"长夜",Year:2024,Retry:0},"legacy same-stamp movie");
            handler.Offline=true;
            check((await Sync()).Contains("DNS")&&db.Find(film.Id)?.Title=="长夜","offline local name");
            handler.Offline=false;
            await Sync();
            check(db.Find(film.Id) is {Tmdb:"2",Plot:"正片"},"same title runtime disambiguation");
            int calls=handler.Calls;
            await Sync();check(handler.Calls==calls,"no requests for complete records");
            var manual=Add(@"另一部\X.2026.mp4",5400);
            manual.Edited=true;manual.Title="自定义";manual.Source="TMDB";manual.PosterLocked=true;manual.Poster="locked";manual.ParsedTitle="X";db.Save(manual);
            await scanner.Run(default);
            check(db.Find(manual.Id) is {Title:"自定义",Poster:"locked"},"manual preservation");
            var a=Add(@"S 山#H河 (2024)\01~4K.mp4",2400);
            var b=Add(@"S 山#H河 (2024)\02~4K.mp4",2400);
            // Recreate the old scanner's stored movie rather than using today's classification.
            b.Group=b.Id;b.Episode=0;b.Numbered=false;b.ParsedTitle="02~";b.ParsedYear=0;
            b.Title="02";b.Tmdb="99";b.Source="TMDB";b.Plot=b.Back=b.Poster="wrong";b.Year=2006;db.Save(b);
            db.Star(b.Group,true);db.Record(b.Id,123,2400,false);
            await scanner.Run(default);
            var corrected=db.Find(b.Id)!;
            check(corrected is {Title:"山河",Year:2024,Episode:2,Tmdb:"",Poster:"",Plot:"",Back:""},"remove bad movie data");
            check(corrected.Group==db.Find(a.Id)?.Group&&corrected.Added==b.Added,"group and added");
            check(db.Last(b.Id)?.Position==123,"retain resume");
            var fav=JsonSerializer.SerializeToElement(db.Snapshot()).GetProperty("favorites");
            check(fav.GetArrayLength()==1&&fav[0].GetString()==corrected.Group,"retain favorite");
            await Sync();
            check(db.Find(a.Id)?.EpisodeTitle=="旧一","initial season");
            Add(@"S 山#H河 (2024)\03~4K.mp4",2400);
            await scanner.Run(default);await Sync();await scanner.Run(default);
            check(db.Films().Count(f=>f.Season==2&&f.EpisodeTitle.StartsWith('新'))==3,"growing show re-evaluation");
            var ambiguous=Add(@"长夜.2024.mkv");
            await Sync();
            check(db.Find(ambiguous.Id)?.Tmdb=="","ambiguous no duration");
            var unknown=Add(@"电影\02.mp4",1200);
            var searches=handler.Searches;
            await Sync();
            check(handler.Searches==searches&&db.Find(unknown.Id)?.Tmdb=="","unexplained number no search");
        }
        finally { temp.Delete(true); }
    }
}
