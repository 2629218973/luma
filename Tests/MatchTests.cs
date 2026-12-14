using System.Net;
using Luma;

static class MatchTests
{
    sealed class Feed:HttpMessageHandler
    {
        public string Title="远山上的来客";
        public bool Multiple,NoBgm,TimedOut,WrongYear,Leak;
        public int Details,Calls;
        public HttpStatusCode Status=HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            if(TimedOut){TimedOut=false;throw new TaskCanceledException();}
            var url=request.RequestUri!;
            if(url.Host=="api.bgm.tv")
            {
                Leak|=url.Query.Contains("api_key")||request.Headers.Authorization!=null;
                if(NoBgm)throw new HttpRequestException(HttpRequestError.ConnectionError);
            }
            if(url.AbsolutePath=="/3/tv/8"&&!url.Query.Contains("include_image_language"))Details++;
            var data=url.AbsolutePath switch
            {
                "/3/search/tv"=>System.Text.Json.JsonSerializer.Serialize(new{results=Enumerable.Range(8,Multiple?2:1).Select(id=>new{id,name=Title,first_air_date=WrongYear?"2019-01-01":"2026-03-01"})}),
                "/3/tv/8" or "/3/tv/9"=>"""{"id":8,"name":"远山上的来客","first_air_date":"2026-03-01","genres":[{"name":"动画"}],"alternative_titles":{"results":[{"title":"远客"}]},"seasons":[{"season_number":1,"episode_count":4}]}""",
                "/3/tv/8/season/1"=>"""{"episodes":[{"episode_number":2,"name":"大雪","overview":"雪夜"}]}""",
                "/v0/search/subjects"=>"""{"total":1,"data":[{"id":42,"type":2,"name_cn":"远山上的来客","date":"2026-03-01","eps":4}]}""",
                "/v0/subjects/42/characters"=>"""[{"actors":[{"name":"小周"}]}]""",
                "/v0/subjects/42/persons"=>"""[{"relation":"导演","name":"小齐"}]""",
                _=>"{}"
            };
            return Task.FromResult(new HttpResponseMessage(Status){Content=new StringContent(data)});
        }
    }
    public static async Task Run(Action<bool,string> check)
    {
        var temp=Directory.CreateTempSubdirectory("Luma-Match-");
        try
        {
            using var db=new Library(temp.FullName);
            db.Add(temp.FullName);db.SetKey("test-only");
            var feed=new Feed();using var http=new HttpClient(feed);
            async Task<Film> Probe(string title,int year=2026,int ep=2)
            {
                var f=Scanner.Parse(temp.FullName,Path.Combine(temp.FullName,"test","S01E02.mp4"));
                f.Title=title;f.Year=year;f.Episode=ep;db.Save(f);
                await new Metadata(db,(_,_,_)=>{},http).Run(true,default);
                return db.Find(f.Id)!;
            }
            check((await Probe("远山上的来客")) is {Cast:"小周",Director:"小齐",Bangumi:42},"supplement missing credits");
            check(!feed.Leak,"credentials isolated");
            feed.Details=0;
            check((await Probe("远客")).Tmdb=="8"&&feed.Details==1,"alternate title, cached details");
            check((await Probe("远山上的來客")).Tmdb=="8","single edit + year");
            check((await Probe("远山上来 的客")).Tmdb=="8","transposition");
            check((await Probe("远山上的来客2")).Tmdb=="","protect sequel");
            check((await Probe("远山上的來客",0)).Tmdb=="","no year no guess");
            check((await Probe("远山上的來客",2026,9)).Tmdb=="","out of range");
            feed.Multiple=true;
            check((await Probe("远山上的來客")).Tmdb=="","ambiguous edit");
            feed.Multiple=false;feed.Title="火王";
            check((await Probe("火旺")).Tmdb=="","short false positive");
            feed.Title="远山上的来客";feed.WrongYear=true;
            check((await Probe(feed.Title)).Tmdb=="","conflicting year");
            feed.WrongYear=false;feed.NoBgm=true;
            check((await Probe(feed.Title)) is {Tmdb:"8",EpisodeTitle:"大雪",Bangumi:0,Retry:>0},"provider failure preserves episode");
            feed.TimedOut=true;
            check((await Probe(feed.Title)).Tmdb=="8","transient timeout");
            foreach(var status in new[]{401,403,407,429,503})
            {
                feed.Status=(HttpStatusCode)status;feed.Calls=0;
                var f=await Probe(feed.Title);
                check(f.Tmdb==""&&db.Get("syncIssue").Contains(status.ToString())&&feed.Calls==(status==503?2:1),$"HTTP {status}");
            }
            using var cancel=new CancellationTokenSource();cancel.Cancel();
            try{await new Metadata(db,(_,_,_)=>{},http).Run(true,cancel.Token);check(false,"cancel");}
            catch(OperationCanceledException){check(true,"cancel");}
        }
        finally{temp.Delete(true);}
    }
}
