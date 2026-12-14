using Luma;

if(args.Length>0)return await Live.Run(args);
int passed=0,failed=0;
void Check(bool ok,string label)
{
    if(ok){passed++;return;}
    Console.WriteLine("FAIL "+label);failed++;
}
const string root=@"D:\影视";
void Parse(string path,string title,int year=0,int episode=0,int season=1,bool numbered=false)
{
    var f=Scanner.Parse(root,Path.Combine(root,path),numbered);
    Check((f.Title,f.Year,f.Episode,f.Season)==(title,year,episode,season),$"{path} => {f.Title} ({f.Year}) S{f.Season} E{f.Episode}");
}
Parse(@"空枪\K-2026-2160p-汉语普通话音轨.mkv","空枪",2026);
Parse(@"Y 雨霖#L铃 (2026)\01~4K.mp4","雨霖铃",2026,1,numbered:true);
Parse(@"R 日#G光之城（2024）\02～1080P.mkv","日光之城",2024,2,numbered:true);
Parse(@"迷雾 (2022)\A.2160p.mkv","迷雾",2022);
Parse(@"电影\X.2022.1080p.mkv","X",2022);
Parse(@"Movies\Up.2009.bluray.mkv","Up",2009);
Parse(@"下载\K-2026-2160p.mkv","K",2026);
Parse(@"科幻\2001 太空漫游 (1968).mkv","2001 太空漫游",1968);
Parse(@"1917.2019.4K.mp4","1917",2019,numbered:true);
Parse(@"2012.2009.mkv","2012",2009);
Parse(@"2046.mkv","2046");
Parse(@"300.2006.1080p.mp4","300",2006,numbered:true);
Parse(@"摄影集\你的名字。 (2016).mkv","你的名字。",2016);
Parse(@"唐朝诡事录：长安\S01E11.2025.2160p.25fps.SDR.WEB-DL.H265.DDP5.1.mkv","唐朝诡事录：长安",2025,11);
Parse(@"剑来\第二季\10-4K.mp4","剑来",0,10,2);
Parse(@"剑来 第二季\第 10 集.mp4","剑来",0,10,2);
Parse(@"三体 (2023)\Season 01\S01E02.mp4","三体",2023,2);
Parse(@"天幕\天幕.S02E09.2160p.mkv","天幕",0,9,2);
Parse(@"天幕\天幕第二季第09集.mkv","天幕",0,9,2);
Parse(@"天幕\天幕.EP03.1080p.mp4","天幕",0,3);
Parse(@"天幕\天幕第十二集.mkv","天幕",0,12);
Parse(@"天幕\天幕EP03.mkv","天幕",0,3);
Parse(@"天幕\天幕 - 03 [1080p].mkv","天幕",0,3,numbered:true);
Parse(@"天幕\[03] 4K.mp4","天幕",0,3,numbered:true);
Parse(@"天幕\天幕_04_2160p.mkv","天幕",0,4,numbered:true);
Parse(@"天幕\[组名] 天幕 S01E04 2160p.mp4","天幕",0,4);
Parse(@"天幕\E12.mp4","天幕",0,12);
Parse(@"三体\03 4K.mp4","三体",0,3,numbered:true);
Parse(@"A计划.1983.mkv","A计划",1983);
Parse(@"头文字D (2005).mp4","头文字D",2005);
Parse(@"流浪地球2.2023.mkv","流浪地球2",2023);
Parse(@"阿Q正传.1981.mkv","阿Q正传",1981);
Parse(@"雪国列车\雪国列车.2013.3840x2160.HEVC.mkv","雪国列车",2013);
Parse(@"新剧\新剧 1x04.mkv","新剧",0,4);
Parse(@"A Beautiful Mind.2001.mkv","A Beautiful Mind",2001);
Parse(@"WALL-E.2008.mkv","WALL-E",2008);
foreach(var sep in new[]{" ",".","_","-","~","～","#","·","+","【","[","—","@","！","•"})
foreach(var quality in new[]{"4K","1080P","2160p","720p","WEB-DL","HEVC"})
{
    string FileName(int i)=>$"{i:D2}{sep}{quality}.mp4";
    var numbered=Scanner.NumberedSeries([FileName(1),FileName(2),FileName(3)]);
    Parse(@"山河\"+FileName(2),"山河",0,2,numbered:numbered);
}
Check(!Scanner.NumberedSeries(["01.mp4"]),"single ambiguous number");
Check(!Scanner.NumberedSeries(["2011.mkv","2012.mkv"]),"year files");
Check(!Scanner.NumberedSeries(["300.2006.mkv","301.2008.mkv"]),"numeric films");
Check(!Scanner.NumberedSeries(["Toy Story 1.mkv","Toy Story 2.mkv"]),"sequels");
Check(!Scanner.NumberedSeries(["300.mkv","301.mkv"]),"ambiguous high numbers");
Check(!Scanner.NumberedSeries(["Movie 1.2020.mkv","Movie 2.2023.mkv"]),"sequels + year");
Check(Scanner.NumberedSeries(["A 01.mkv","A 02.mkv"]),"padded show");
Check(Scanner.NumberedSeries(["01.mkv","04.mkv","07.mkv"]),"partial show");
Check(!Scanner.NumberedSeries(["A 01.mkv","B 02.mkv"]),"different prefixes");
Parse(@"新剧\新剧 - 01 [4K].mkv","新剧",0,1,numbered:true);
Parse(@"新剧\S02E03 - 2026 - WEB-DL.mkv","新剧",2026,3,2);
Parse(@"剧集\第十一季\第十五集.mp4","剧集",0,15,11);
Parse(@"新剧\０３～４Ｋ.mp4","新剧",0,3,numbered:true);
Parse(@"新剧\Season 2\03 - 旅途.mp4","新剧",0,3,2);
Parse(@"新剧\Season 2\03.4K.mp4","新剧",0,3,2);
Parse(@"新剧\S00E01.mp4","新剧",0,1,0);
Parse(@"电影\第十一回.2021.mkv","第十一回",2021);
Parse(@"电影\28 Days Later (2002) BluRay.mkv","28 Days Later",2002);
Parse(@"电影\X战警 (2000).mkv","X战警",2000);
Parse(@"电影\末日.2024.1080p.mkv","末日",2024);
Parse(@"电影\黑客帝国.1999.WEB-DL.1080p.mkv","黑客帝国",1999);
Parse(@"迷雾 (2026)\正片.mkv","迷雾",2026);
Parse(@"白日梦\video.mkv","白日梦");
Parse(@"白日梦\真正的电影.2020.mkv","真正的电影",2020);
Parse(@"新剧\S01E02.mp4","新剧",0,2);
Parse(@"H 火丨旺 (2026)\04_4K.mp4","火旺",2026,4,numbered:true);
foreach(var sep in new[]{"丨","〡","│","┃","｜","￨","╎","┆","‖","︱","∣","︳","\u200b","\u2060","\ufeff","◆","★","☆","✦","♡","※"})
{
    Parse($@"S 山{sep}河 (2024)\01-4K.mp4","山河",2024,1,numbered:true);
    Parse($@"新{sep}剧{sep}场.2022.mkv","新剧场",2022);
}
Parse(@"二〇二〇.2021.mkv","二〇二〇",2021);
Parse(@"丨.2024.mkv","丨",2024);
Parse(@"甲一乙.2024.mkv","甲一乙",2024);
Parse(@"星际·穿越.2014.mkv","星际·穿越",2014);
Parse(@"A计划续集.1987.mkv","A计划续集",1987);
Parse(@"海上钢琴师.1998.mkv","海上钢琴师",1998);
Parse(@"D 冬城丨L猎凶 (2026)\01丨4K.mp4","冬城猎凶",2026,1);
Parse(@"冬城猎凶\01丨4K.mp4","冬城猎凶",0,1);
foreach(var sep in new[]{"丨","│","┃","｜","〡","┆","—","~","_",".","-","+","#"," ","◆","【","[","·","🟠"})
{
    Parse($@"海岸线 (2025)\01{sep}4K.mp4","海岸线",2025,1);
    Parse($@"Z 追丨G光者\09{sep}1080P.WEB-DL.mkv","追光者",0,9);
    Check(Scanner.NumberedSeries([$"01{sep}4K.mp4",$"02{sep}4K.mp4"]),"episode batch separator "+sep);
}
Parse(@"海岸线\01.mp4","海岸线",0,1);
Parse(@"海岸线\001.mkv","海岸线",0,1);
Parse(@"海岸线\11-4K.mp4","海岸线",0,11);
Parse(@"海岸线\1 1080p.mkv","海岸线",0,1);
Parse(@"海岸线\０１丨４Ｋ.mp4","海岸线",0,1);
Parse(@"海岸线\[01]【4K】.mp4","海岸线",0,1);
Parse(@"海岸线\海岸线 01丨4K.mp4","海岸线",0,1);
Parse(@"Movies\01丨4K.mp4","01");
Parse(@"电影\1917丨4K.mp4","1917");
Parse(@"科幻\2046.2004.1080p.mkv","2046",2004);
Parse(@"电影\24.2016.4K.mp4","24",2016);
Parse(@"海岸线\300.4K.mp4","300");
Parse(@"海岸线\其他作品 02.4K.mp4","其他作品 02");
Parse(@"海岸线\电影 2.mkv","电影 2");
await Scenarios.Run(Check);
await MatchTests.Run(Check);
await FolderTests.Run(Check);
await StabilityTests.Run(Check);
var one=Scanner.Parse(root,Path.Combine(root,"青山","S01E01.mkv"));
var two=Scanner.Parse(root,Path.Combine(root,"青山","S01E02.mkv"));
Check(Cinema.Following(one,[one,two])==two,"same season");
two.Missing=true;Check(Cinema.Following(one,[two])==null,"missing episode");
two.Missing=false;two.Season=2;Check(Cinema.Following(one,[two])==null,"no season crossing");
two.Season=1;two.Episode=3;Check(Cinema.Following(one,[two])==null,"no gap crossing");
var rng=new Random(325);
uint[] Noise()=>Enumerable.Range(0,1600).Select(_=>(uint)rng.NextInt64(0,1L<<32)).ToArray();
var a=Noise();var b=Noise();
Check(PlaybackAnalysis.Compare(a,b,0,false)==null,"unrelated audio");
Check(PlaybackAnalysis.Compare(new uint[600],new uint[600],0,false)==null,"silence");
Array.Copy(a,210,b,84,630);
Check(PlaybackAnalysis.Compare(a,b,0,false) is {Kind:"intro",Start:>25 and <31,End:>100 and <110},"offset intro");
Check(PlaybackAnalysis.Compare(a,b,1000,true) is {Kind:"outro",Start:>1025,End:>1100},"offset outro");
Console.WriteLine($"passed={passed} failed={failed}");
return failed==0?0:1;
