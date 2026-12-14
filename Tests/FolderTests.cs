using Luma;
using System.Text.Json;

static class FolderTests
{
    public static async Task Run(Action<bool,string> check)
    {
        var temp=Directory.CreateTempSubdirectory("Luma-Rename-");
        try
        {
            using var db=new Library(temp.FullName);
            var root=Directory.CreateDirectory(Path.Combine(temp.FullName,"影视")).FullName;
            db.Add(root);
            var scanner=new Scanner(db,(_,_,_)=>{});
            var original=Path.Combine(root,"D 冬城丨L猎凶 (2026)");
            var plain=Path.Combine(root,"冬城猎凶");
            const string filename="01丨4K.mp4";
            Film Seed(string folder,bool missing=false)
            {
                var path=Path.Combine(folder,filename);
                if(!missing){Directory.CreateDirectory(folder);File.WriteAllBytes(path,[1,2,3]);}
                var film=Scanner.Parse(root,path);
                film.Duration=3211;film.Size=3;film.Missing=missing;
                film.Stamp=Library.Hash("3:"+string.Join(':',new[]{path,"no.nfo","no.nfo"}.Select(x=>File.GetLastWriteTimeUtc(x).Ticks)));
                db.Save(film);return film;
            }
            var current=Seed(plain);
            var legacy=Seed(original,true);
            legacy.Stamp=current.Stamp;
            foreach(var film in new[]{legacy,current})
            {
                film.Title=film.ParsedTitle="01丨";film.Episode=0;film.ParsedYear=film.Year=0;film.Group=film.Id;
                film.Numbered=false;film.Retry=long.MaxValue;db.Save(film);
                File.WriteAllBytes(Path.Combine(db.Cache,film.Id+film.Stamp+".jpg"),[1]);
            }
            db.Star(legacy.Id,true);db.Record(legacy.Id,67,3211,false);
            await scanner.Run(default);
            var first=db.Find(current.Id)!;
            check(first is {Title:"冬城猎凶",Episode:1,Season:1,Retry:0,Missing:false},"upgrade failed single");
            check(db.Films().Count==1&&db.Find(legacy.Id)==null,"legacy duplicate removed");
            check(db.Last(first.Id)?.Position==67&&db.Last(legacy.Id)==null,"moved resume");
            var favorites=JsonSerializer.SerializeToElement(db.Snapshot()).GetProperty("favorites");
            check(favorites.GetArrayLength()==1&&favorites[0].GetString()==first.Group,"moved favorite");
            first.Source="TMDB";first.Tmdb="90";first.EpisodeTitle="旧集名";first.Year=2026;db.Save(first);
            Directory.Move(plain,original);
            var moved=Scanner.Parse(root,Path.Combine(original,filename));
            moved.Stamp=first.Stamp;moved.Duration=first.Duration;moved.Size=first.Size;db.Save(moved);
            await scanner.Run(default);await scanner.Run(default);
            check(db.Films().Single() is {EpisodeTitle:"旧集名",Source:"TMDB",Year:2026},"renamed metadata retained offline");
            var duplicate=Seed(plain);duplicate.Stamp=first.Stamp;
            File.SetLastWriteTimeUtc(duplicate.Path,File.GetLastWriteTimeUtc(moved.Path));db.Save(duplicate);
            await scanner.Run(default);
            check(db.Films().Count==2,"two present copies retained");
            db.Record(duplicate.Id,123,3211,false);
            File.Delete(duplicate.Path);
            await scanner.Run(default);
            check(db.Find(duplicate.Id)?.Missing==true&&db.Last(moved.Id)?.Position==67&&db.Last(duplicate.Id)?.Position==123,"deleting pre-existing duplicate does not combine progress");
            File.WriteAllBytes(duplicate.Path,[1,2,3]);
            File.SetLastWriteTimeUtc(duplicate.Path,File.GetLastWriteTimeUtc(moved.Path));
            await scanner.Run(default);
            check(db.Find(duplicate.Id)?.Missing==false,"remount duplicate");
            var probe=Path.Combine(temp.FullName,"sample.bin");
            byte[] data=new byte[1024*1024];
            File.WriteAllBytes(probe,data);
            string Sample(){using var stream=File.OpenRead(probe);return Scanner.Fingerprint(stream);}
            var fingerprint=Sample();
            File.SetLastWriteTimeUtc(probe,DateTime.UtcNow.AddDays(-1));
            check(fingerprint==Sample(),"sample unaffected by timestamp");
            data[data.Length/2]=7;File.WriteAllBytes(probe,data);
            check(fingerprint!=Sample(),"equal size different middle block");
            var unrelated=Seed(Path.Combine(root,"其他剧"),true);unrelated.Stamp=first.Stamp;db.Save(unrelated);
            await scanner.Run(default);
            check(db.Films().Count==3,"ambiguous absent file retained");
            var movie=Scanner.Parse(root,Path.Combine(root,"电影片名","01-4K.mp4"),movieHint:true);
            check(movie.Episode==0,"explicit movie metadata wins");
        }
        finally{temp.Delete(true);}
    }
}
