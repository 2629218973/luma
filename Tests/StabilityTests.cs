using Luma;
using System.Diagnostics;
using System.Text.Json;

static class StabilityTests
{
    public static async Task Run(Action<bool,string> check)
    {
        var home=Directory.CreateTempSubdirectory("Luma-Stability-");
        try
        {
            var root=Directory.CreateDirectory(Path.Combine(home.FullName,"media")).FullName;
            var point=Path.Combine(home.FullName,"recovery.db");
            using(var db=new Library(home.FullName))
            {
                db.Add(root);
                var f=Scanner.Parse(root,Path.Combine(root,"show","S01E01.mp4"));
                db.Save(f);db.Record(f.Id,90,1200,false);db.Set("homeLayout","feature,resume,latest,liked,-movie,-series");
                Directory.Move(root,root+".offline");
                await new Scanner(db,(_,_,_)=>{}).Run(default);
                check(db.Offline.SequenceEqual([root])&&db.Find(f.Id)?.Missing==false,"unmounted root preserves file");
                Directory.Move(root+".offline",root);
                check(db.RefreshAvailability()&&db.Offline.Length==0&&db.Last(f.Id)?.Position==90,"root reconnected");
                var previews=Directory.CreateDirectory(Path.Combine(db.Cache,"previews")).FullName;
                var hash=Library.Hash("test");
                var poster=Path.Combine(db.Cache,hash+"-5.jpg");var other=Path.Combine(previews,"other.jpg");
                foreach(var path in new[]{poster,other,Path.Combine(previews,hash+"-1.jpg"),Path.Combine(previews,hash+".fp")})File.WriteAllBytes(path,[1,2,3]);
                check(JsonSerializer.SerializeToElement(db.Maintenance()).GetProperty("size").GetInt64()==6,"cache scope");
                db.ClearPreviews();
                check(File.Exists(poster)&&Directory.GetFiles(previews).Single()==other,"cache cleanup preserves artwork");
                db.CreatePoint();db.Record(f.Id,100,1200,false);db.Set("homeLayout","changed");db.RestorePoint();
                check(db.Last(f.Id)?.Position==90&&db.Get("homeLayout").StartsWith("feature"),"restore verified point");
                db.RestorePoint(true);
                check(db.Last(f.Id)?.Position==100&&db.Get("homeLayout")=="changed","undo restore");
                File.WriteAllText(point,"not a database");
                bool refused=false;
                try{db.RestorePoint();}catch(Exception ex) when(ex is Microsoft.Data.Sqlite.SqliteException or InvalidDataException){refused=true;}
                check(refused&&db.Last(f.Id)?.Position==100,"corrupt point refused");
                db.CreatePoint();
            }
            File.WriteAllText(Path.Combine(home.FullName,"library.db"),"broken database");
            using var reopened=Library.OpenDesktop(home.FullName,()=>true);
            check(reopened.Films().Count==1&&Directory.GetDirectories(home.FullName,"damaged-*").Length==1,"recover startup and archive");
            using(var seed=new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder{DataSource=Path.Combine(home.FullName,"library.db"),Pooling=false}.ToString()))
            {
                seed.Open();using var command=seed.CreateCommand();
                command.CommandText="""
                    WITH RECURSIVE s(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM s WHERE n<10000)
                    INSERT INTO films SELECT 'id'||n,@root,json_object('id','id'||n,'root',@root,'title','电影'||n,'path',@root||n,'group','show'||((n-1)/10),'episode',(n-1)%10+1) FROM s
                    """;
                command.Parameters.AddWithValue("@root",root);command.ExecuteNonQuery();
            }
            var sw=Stopwatch.StartNew();var count=reopened.Films().Count;var total=sw.ElapsedMilliseconds;
            sw.Restart();var selection=JsonSerializer.SerializeToElement(reopened.PlaybackSnapshot("id10000"),Library.Json);
            Console.WriteLine($"Stress: {count} records read {total} ms, active series snapshot {sw.ElapsedMilliseconds} ms");
            check(count==10001&&selection.GetProperty("films").GetArrayLength()==10,"large library selection");
        }
        finally{home.Delete(true);}
    }
}
