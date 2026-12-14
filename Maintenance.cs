using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Luma;

sealed partial class Library
{
    static string Point(string home,bool previous=false)=>Path.Combine(home,previous?"before-restore.db":"recovery.db");
    string Home=>Path.GetDirectoryName(Cache)!;
    static SqliteConnection ConnectFile(string path,bool readOnly)
    {
        var connection=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false,
            Mode=readOnly?SqliteOpenMode.ReadOnly:SqliteOpenMode.ReadWriteCreate}.ToString());
        try{connection.Open();return connection;}
        catch{connection.Dispose();throw;}
    }
    static void Validate(SqliteConnection source)
    {
        using var check=source.CreateCommand();
        check.CommandText="PRAGMA quick_check";
        if(check.ExecuteScalar()?.ToString()!="ok")throw new InvalidDataException("数据库完整性检查失败");
        check.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('films','favorites','roots','history','galleries','options')";
        if((long)check.ExecuteScalar()! !=6)throw new InvalidDataException("恢复点不完整");
        foreach(var (table,type) in new[]{("films",typeof(Film)),("history",typeof(Progress)),("galleries",typeof(Gallery))})
        {
            check.CommandText=$"SELECT data FROM {table}";
            using var rows=check.ExecuteReader();
            while(rows.Read())if(JsonSerializer.Deserialize(rows.GetString(0),type,Json)==null)throw new InvalidDataException("片库记录损坏");
        }
    }
    static void CopyVerified(SqliteConnection source,string destination)
    {
        var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=ConnectFile(temp,false))
            {
                source.BackupDatabase(output);
                using var journal=output.CreateCommand();journal.CommandText="PRAGMA journal_mode=DELETE";journal.ExecuteScalar();
                Validate(output);
            }
            File.Move(temp,destination,true);
        }
        finally{File.Delete(temp);}
    }
    public void CreatePoint(){lock(gate)CopyVerified(db,Point(Home));}
    public void RestorePoint(bool previous=false)
    {
        lock(gate)
        {
            using var source=ConnectFile(Point(Home,previous),true);
            Validate(source);
            if(!previous)CopyVerified(db,Point(Home,true));
            source.BackupDatabase(db);
            Exec("PRAGMA journal_mode=WAL");
        }
    }
    public static Library OpenDesktop(string home,Func<bool> confirm)
    {
        var path=Path.Combine(home,"library.db");
        try
        {
            if(File.Exists(Point(home))&&(!File.Exists(path)||new FileInfo(path).Length==0))throw new InvalidDataException("片库数据库缺失");
            return new Library(home);
        }
        catch(Exception e) when((e is SqliteException {SqliteErrorCode:11 or 26} or InvalidDataException)&&File.Exists(Point(home)))
        {
            if(!confirm())throw;
            using var source=ConnectFile(Point(home),true);
            Validate(source);
            var staged=path+".verified";
            CopyVerified(source,staged);
            var archive=Directory.CreateDirectory(Path.Combine(home,"damaged-"+Guid.NewGuid().ToString("N"))).FullName;
            foreach(var suffix in new[]{"","-wal","-shm","-journal"})
                if(File.Exists(path+suffix))File.Move(path+suffix,Path.Combine(archive,"library.db"+suffix));
            File.Move(staged,path);
            return new Library(home);
        }
    }
    static readonly Regex Generated=new(@"^[0-9A-F]{32}(?:-\d+\.jpg|\.fp)$",RegexOptions.CultureInvariant);
    IEnumerable<FileInfo> Previews()
    {
        var folder=new DirectoryInfo(Path.Combine(Cache,"previews"));
        if(!folder.Exists||folder.Attributes.HasFlag(FileAttributes.ReparsePoint))return [];
        return folder.EnumerateFiles().Where(x=>Generated.IsMatch(x.Name)&&!x.Attributes.HasFlag(FileAttributes.ReparsePoint));
    }
    public void ClearPreviews(){foreach(var file in Previews())file.Delete();}
    public object Maintenance()
    {
        string Date(bool previous)=>File.Exists(Point(Home,previous))?File.GetLastWriteTime(Point(Home,previous)).ToString("yyyy-MM-dd HH:mm"):"";
        return new{size=Previews().Sum(x=>x.Length),point=Date(false),previous=Date(true)};
    }
}
