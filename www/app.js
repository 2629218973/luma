'use strict';
const $=s=>document.querySelector(s), $$=s=>[...document.querySelectorAll(s)];
const page=$('#page'), topbar=$('#top'), overlay=$('#overlay'), popup=$('#popup');
const html=x=>String(x??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
function icon(name,size=20){
  const nodes=icons[name]||icons.CircleAlert;
  return `<svg aria-hidden="true" width="${size}" height="${size}" viewBox="0 0 24 24" stroke="currentColor" fill="none" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.8">${nodes.map(([tag,attrs])=>`<${tag} ${Object.entries(attrs).map(([k,v])=>`${k}="${html(v)}"`).join(' ')}/>`).join('')}</svg>`;
}
function btn(action,name,title,id='',cls='round glass',size=19){return `<button class="${cls}" data-do="${action}" data-id="${html(id)}" data-tip="${html(title)}" aria-label="${html(title)}">${icon(name,size)}</button>`}
function command(action,name,label,id='',cls='glass pill'){return `<button class="${cls}" data-do="${action}" data-id="${html(id)}">${icon(name,18)}${html(label)}</button>`}
const post=(action,id='',text='',value=0)=>window.chrome.webview.postMessage({action,id,text,value});
let openingTimer;
function showOpening(busy){
  clearTimeout(openingTimer);$('#opening')?.remove();
  if(!busy)return;
  openingTimer=setTimeout(()=>{
    const box=document.createElement('aside');box.id='opening';box.className='glass';
    box.innerHTML=`${icon('LoaderCircle',18)}<span role="status">正在打开视频</span><button class="plain" aria-label="取消播放">${icon('X',16)}</button>`;
    box.querySelector('button').onclick=()=>post('stop');document.body.append(box);
  },220);
}
document.addEventListener('keydown',e=>{
  if(e.key==='Escape'&&$('#opening')){e.stopImmediatePropagation();post('stop')}
},true);
const pad=n=>String(n).padStart(2,'0');
const time=n=>{n=Math.floor(Math.max(0,n||0));return (n>=3600?Math.floor(n/3600)+':':'')+pad(Math.floor(n/60)%60)+':'+pad(n%60)};
const length=n=>n<60?`${Math.floor(n)} 秒`:`${n>=3600?Math.floor(n/3600)+' 小时 ':''}${Math.floor(n/60)%60} 分钟`;
const episode=f=>`S${pad(f.season)} E${pad(f.episode)}`;
const art=f=>f?.back||f?.still||f?.poster||'';
const album=f=>state.galleries?.[(f.episode?'tv/':'movie/')+f.tmdb]||{};
const scenes=f=>[...new Set([f.back,...album(f).backs||[],...episodes(f).map(x=>x.still)].filter(Boolean))].slice(0,12);
const quality=f=>f.width>=7600?'8K':f.width>=3800||f.height>=2160?'4K':f.width>=1900||f.height>=1080?'FHD':f.height>=700?'HD':'';
const fmtSize=n=>n<1073741824?(n/1048576).toFixed(0)+' MB':(n/1073741824).toFixed(2)+' GB';
const demo={id:'demo',group:'demo',title:'辛特尔',original:'Sintel',year:2010,genres:'动画、奇幻、冒险',plot:'暴雪封住了山口，辛特尔仍在寻找一只失散的幼龙。一路上，风沙和冰雪掩埋了足迹，时间也悄然改变了她记忆里的世界。',director:'Colin Levy',cast:'Halina Reijn、Thom Hoffman',duration:52.2,height:1080,codec:'H264',poster:'assets/poster.jpg',back:'assets/hero.jpg',source:'Blender Foundation · 预告片',added:0};
const chapters=[['雪境',5.6],['避风之所',12],['追寻',18.8],['初飞',24.1],['重逢',29.3],['沙丘',36]];
const tabs={home:['House','首页'],movie:['Clapperboard','电影'],series:['TvMinimal','剧集'],favorites:['Heart','收藏']};
let state={films:[],options:{},roots:[],history:{},favorites:[]}, all=[], groups=new Map(), byId=new Map(), status=null;
let view='home', detail='', season=1, feature=0, query='', modal='', sequence=[], pstate=null;
let filter={genre:'',year:'',watch:'',sort:'最近加入',rating:''},more=60;
let toastTimer,tipTimer;
const isDemo=()=>!state.films.length&&!state.roots.length&&state.options.sample!=='off';
let likedGroups=new Set();
const fav=f=>likedGroups.has(f.group);
const unavailable=f=>f.offline?'目录离线':f.missing?'文件缺失':'';
const historyOf=f=>state.history[f.id];
const progress=f=>{const h=historyOf(f);return !h||h.watched?0:Math.min(100,h.position/(h.length||f.duration||1)*100)};
const episodes=f=>groups.get(f.group)||[f];
function nextLocal(f){
  return f.episode?episodes(f).find(x=>!x.missing&&x.season===f.season&&x.episode===f.episode+1):null;
}
function continuation(last){
  if(!last)return null;
  if(progress(last))return last.missing?null:last;
  if(!historyOf(last)?.watched)return null;
  const next=nextLocal(last);
  return next&&!historyOf(next)?.watched?next:null;
}
function focusItem(f,selectedSeason=null){
  const items=episodes(f).filter(x=>selectedSeason===null||x.season===selectedSeason);
  const available=items.filter(x=>!x.missing);
  const seen=items.filter(historyOf).sort((a,b)=>historyOf(b).at-historyOf(a).at);
  return continuation(seen[0])||seen.find(x=>!x.missing&&progress(x))||available.find(x=>!historyOf(x)?.watched)||available[0]||items[0]||f;
}
function seasonSummary(items){
  const valid=items.filter(x=>!x.missing||x.offline),present=new Set(valid.map(x=>x.episode));
  const gaps=[];
  let prior=0;
  for(const n of [...present].sort((a,b)=>a-b)){
    if(n>prior+1)gaps.push(n===prior+2?`${prior+1}`:`${prior+1}–${n-1}`);
    prior=n;
  }
  const missing=[...new Set(items.filter(x=>x.missing&&x.episode>prior).map(x=>x.episode))];
  gaps.push(...missing);
  const seen=new Set(valid.filter(x=>historyOf(x)?.watched).map(x=>x.episode));
  return {count:present.size,seen:seen.size,gaps:gaps.join('、')};
}
function index(){
  const entries=isDemo()?[demo]:state.films;
  likedGroups=new Set(state.favorites);
  const offline=new Set(state.offline);
  for(const f of entries){f.offline=offline.has(f.root);if(f.offline)f.missing=true}
  byId=new Map(entries.map(x=>[x.id,x]));groups=new Map();
  for(const f of entries){if(!groups.has(f.group))groups.set(f.group,[]);groups.get(f.group).push(f)}
  all=[...groups.values()].map(list=>{
    list.sort((a,b)=>a.season-b.season||a.episode-b.episode);
    const representative=list.find(x=>!x.missing)||list[0];
    representative.latest=list.reduce((t,x)=>x.missing?t:Math.max(t,x.added),0);
    return representative;
  }).sort((a,b)=>b.latest-a.latest);
}
function toast(message){const t=$('#toast');t.textContent=message;t.classList.add('show');clearTimeout(toastTimer);toastTimer=setTimeout(()=>t.classList.remove('show'),3200)}
function header(){
  const active=view in tabs?view:'';
  if(!$('#nav')) topbar.innerHTML=`<div class="brand"><img src="assets/logo.png" alt="">映屿</div>
    <nav id="nav" class="glass"><i></i>${Object.entries(tabs).map(([key,[sym,label]])=>command('nav',sym,label,key,'navitem')).join('')}</nav>
    <div class="tools">${btn('search','Search','搜索')}${btn('add','FolderPlus','添加影视目录')}${btn('settings','Settings','设置')}</div>
    <div class="window">${btn('min','Minus','最小化','','plain',15)}${btn('max','Square','最大化 / 还原','','plain',13)}${btn('close','X','关闭','','plain',16)}</div>`;
  $$('#nav button').forEach(b=>b.classList.toggle('on',b.dataset.id===active));
  const current=$('#nav .on'), thumb=$('#nav i');
  thumb.style.opacity=current?1:0;
  if(current){thumb.style.transform=`translateX(${current.offsetLeft}px)`;thumb.style.width=current.offsetWidth+'px'}
  $$('.tools button').forEach(b=>b.classList.toggle('on',b.dataset.do===view));
  topbar.classList.toggle('solid',page.scrollTop>36);
}
function star(f){return btn('star','Heart',fav(f)?'取消收藏':'收藏',f.id,'round glass heart '+(fav(f)?'on':''),21)}
function play(f){return command('play','Play',unavailable(f)||(progress(f)&&state.options.resume!=='off'?'继续播放':f.id==='demo'?'播放预告片':f.episode?`播放第 ${f.episode} 集`:'播放'),f.id,'pill primary')}
function meta(f,file=focusItem(f)){
  return `<div class="meta">${f.rating>0?`<strong>${icon('Star',15)}${f.rating.toFixed(1)}</strong>`:''}${[f.year||'',f.episode?`${episodes(f).length} 集`:f.duration?length(f.duration):'',f.genres?.split(/[、,，|/]/).slice(0,3).join(' · ')].filter(Boolean).map(x=>`<span>${html(x)}</span>`).join('')}${[quality(file),file.range?.startsWith('HDR')?file.range:'',file.audio?.split(' / ')[0]].filter(Boolean).map(x=>`<small>${html(x)}</small>`).join('')}</div>`;
}
function picture(src,cls='',lazy=false){return src?`<img class="${cls}" draggable="false" ${lazy?'loading="lazy"':''} src="${html(src)}" alt="">`:`<div class="fallback ${cls}">${icon('Film',42)}</div>`}
function card(f,wide=false){
  const selected=wide?f:focusItem(f), h=historyOf(selected), percent=progress(selected);
  const src=wide?(f.still||art(f)):f.poster||art(f);
  const sub=wide?[f.episode?episode(f):'',h?.watched?'已看完':h?`剩余 ${length(Math.max(0,h.length-h.position))}`:'下一集'].filter(Boolean).join(' · '):[f.year||'',f.episode?`${episodes(f).length} 集`:f.genres?.split(/[、,，|/]/)[0]||'电影'].filter(Boolean).join(' · ');
  return `<article class="card ${wide?'wide':''}" data-for="${f.id}"><button data-do="detail" data-id="${f.id}" class="tile">
    <div class="image">${picture(src,'',true)}${!f.poster&&!wide?`<b>${html(f.title)}</b>`:''}${selected.missing?`<em>${unavailable(selected)}</em>`:!wide&&f.rating?`<em class="score">${icon('Star',12)}${f.rating.toFixed(1)}</em>`:''}
    ${percent?`<div class="progress"><i style="width:${percent}%"></i></div>`:h?.watched?`<span class="seen">${icon('Check',15)}</span>`:''}</div>
    <div class="caption"><b>${html(f.title)}</b><span>${html(sub)}</span></div></button>
    ${!selected.missing?btn('play','Play','播放',selected.id,'playhover glass round'):''}${btn('context','Ellipsis','更多',f.id,'morebtn round',17)}</article>`;
}
function row(title,content,action=''){
  return `<section class="row"><div class="sectionline"><h2>${html(title)}</h2>${action?btn(action,'ChevronRight','查看全部','','plain',21):''}<div class="rowarrows">${btn('left','ChevronLeft','上一页','','round small glass')}${btn('right','ChevronRight','下一页','','round small glass')}</div></div><div class="rail">${content}</div></section>`;
}
function chaptersRow(){return row('精彩片段',chapters.map(([label,at],i)=>`<button class="tile scene" data-do="chapter" data-id="${i}"><div class="image">${picture(`assets/scene${i}.jpg`)}<small>${time(at)}</small><i>${icon('Play',22)}</i></div><div class="caption"><b>${label}</b></div></button>`).join(''))}
function empty(title,action='add',label='添加影视目录',sym='FolderPlus'){
  return `<div class="empty">${icon(action==='clear'?'Search':action==='films'?'Heart':'Clapperboard',44)}<h2>${title}</h2>${command(action,sym,label)}</div>`;
}
const historyList=()=>[...byId.values()].filter(historyOf).sort((a,b)=>historyOf(b).at-historyOf(a).at);
function featured(){const items=[];for(const f of all){if(!f.missing&&art(f))items.push(f);if(items.length===6)break}return items.length?items:all.slice(0,6)}
function hero(f,detailMode=false){
  const sample=f.id==='demo', item=focusItem(f,detailMode&&f.episode?season:null), choices=featured();
  const logo=f.localLogo||(!f.title.includes('：')&&album(f).logo);
  return `<section class="hero ${detailMode?'detailhero':''}">
    ${picture(art(f),'backdrop'+(!f.back&&f.still?' frame':''))}<div class="shade"></div>
    <div class="intro">${sample?`<div class="kicker">${icon('Clapperboard',16)} 开放短片 · 样片</div>`:''}
    <h1 class="${sample?'sample':''} ${f.title.length>12?'long':''}">${logo?picture(logo,'wordmark'):''}<span>${html(f.title)}</span></h1>
    ${detailMode&&f.original&&f.original!==f.title?`<div class="original">${html(f.original)}</div>`:''}
    ${meta(f,item)}${!detailMode&&f.plot?`<p>${html(f.plot)}</p>`:''}
    <div class="actions">${play(item)}${detailMode&&f.episode?btn('jumpEpisodes','ListVideo','选集',f.id):''}${star(f)}${detailMode?btn('context','Ellipsis','更多',f.id):btn('detail','Info','影片详情',f.id,'glass round',21)}</div></div>
    ${!detailMode&&choices.length>1?`<div class="pager glass">${choices.map((_,i)=>`<button aria-label="第 ${i+1} 部" data-do="feature" data-id="${i}" class="${feature===i?'on':''}"></button>`).join('')}</div>`:''}</section>`;
}
const homeParts={feature:['Image','焦点大图'],resume:['CirclePlay','继续观看'],latest:['History','最近加入'],liked:['Heart','我的收藏'],movie:['Clapperboard','电影'],series:['TvMinimal','剧集']};
const defaultLayout='feature,resume,latest,liked,-movie,-series';
function homeLayout(value=state.options.homeLayout||defaultLayout){
  const list=value.split(',').map(s=>({key:s.replace(/^-/g,''),on:!s.startsWith('-')}));
  if(list.length!==Object.keys(homeParts).length||!list.some(x=>x.on)||new Set(list.map(x=>x.key)).size!==list.length||list.some(x=>!Object.hasOwn(homeParts,x.key)))return homeLayout(defaultLayout);
  return list;
}
function home(){
  if(!all.length)return `<div class="inner blank">${empty(status?'正在建立片库':'还没有影片')}</div>`;
  const choices=featured();feature%=choices.length;
  const visited=new Set(),recent=[];
  for(const last of historyList()){
    if(visited.has(last.group))continue;
    visited.add(last.group);
    const item=continuation(last);if(item)recent.push(item);
  }
  if(isDemo())return hero(choices[feature])+`<div class="shelves">${chaptersRow()}</div>`;
  const feeds={resume:()=>recent,latest:()=>all,liked:()=>all.filter(fav),movie:()=>all.filter(f=>!f.episode),series:()=>all.filter(f=>f.episode)};
  const links={resume:'history',latest:'films',liked:'favorites',movie:'movie',series:'series'};
  const sections=[];
  for(const {key,on} of homeLayout()){
    if(!on)continue;
    if(key==='feature'){sections.push(hero(choices[feature]));continue}
    const list=feeds[key]().slice(0,key==='resume'?12:18);
    if(list.length)sections.push(row(homeParts[key][1],list.map(f=>card(f,key==='resume')).join(''),links[key]));
  }
  return `<div class="homeSections">${sections.join('')||empty('当前栏目暂无内容','films','浏览片库','Film')}
    <footer>${state.history&&Object.keys(state.history).length?command('history','History','观看记录','','textbtn'):''}${command('layout','SlidersHorizontal','自定义首页','','textbtn')}</footer></div>`;
}
