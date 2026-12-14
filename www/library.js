'use strict';
const genres=f=>f.genres?.split(/[,、，|/]/).map(x=>x.trim()).filter(Boolean)||[];
function select(name,label,which='filter'){
  const active=filter[name];
  return `<button data-do="${which}" data-id="${name}" class="glass pill select ${name!=='sort'&&active?'chosen':''}">${name==='sort'?icon('ArrowUpDown',16):''}${html(active||label)}${icon('ChevronDown',14)}</button>`;
}
function filtered(){
  const keyword=query.toLowerCase().trim().split(/\s+/);
  const source=view==='history'?historyList():all;
  return source.filter(f=>{
    if(view==='history')return true;
    if(view==='movie'&&f.episode||view==='series'&&!f.episode||view==='favorites'&&!fav(f))return false;
    if(view==='search'){
      const text=f.searchText??=([f.title,f.parsedTitle,f.original,f.director,f.cast,f.genres,f.year,...(album(f).people||[]).map(x=>x.name),...episodes(f).map(x=>x.episodeTitle+' '+x.path?.split('\\').slice(-2).join(' '))].join(' ')).toLowerCase();
      if(!keyword.every(k=>text.includes(k)))return false;
    }
    if(filter.genre&&!genres(f).includes(filter.genre)||filter.year&&+filter.year!==f.year)return false;
    if(filter.watch){
      const watched=episodes(f).every(x=>historyOf(x)?.watched),started=episodes(f).some(historyOf);
      if(filter.watch!==(watched?'已看完':started?'观看中':'未观看'))return false;
    }
    if(filter.rating&&!(f.rating>=parseInt(filter.rating)))return false;
    return true;
  }).sort((a,b)=>view==='history'?0:filter.sort==='评分最高'?(b.rating||0)-(a.rating||0):filter.sort==='片名顺序'?a.title.localeCompare(b.title,'zh-CN'):filter.sort==='发行年份'?b.year-a.year:b.latest-a.latest);
}
function results(){
  const items=filtered(),rows=items.slice(0,more);
  $('#total').textContent=items.length+(view==='history'?' 条':' 部');
  $('#grid').innerHTML=rows.map(f=>card(f,view==='history')).join('')||(
    view==='favorites'&&!all.some(fav)?empty('还没有收藏','films','浏览片库','Film'):
    view==='history'?empty('还没有观看记录','films','浏览片库','History'):
    !all.length||view==='series'&&!all.some(x=>x.episode)||view==='movie'&&!all.some(x=>!x.episode)?empty(view==='series'?'还没有剧集':'还没有影片'):
    empty('没有符合条件的影片','clear','清空筛选','RotateCcw'));
  $('#more').hidden=items.length<=more;
}
function browse(){
  const title=tabs[view]?.[1]||({films:'全部影视',history:'观看记录',search:'搜索'})[view];
  return `<div class="inner"><div class="heading">${['history','films','search'].includes(view)?btn('back','ChevronLeft','返回'):''}<h1>${title}</h1><span id="total"></span>
    ${view!=='history'?command('history','History','观看记录','','textbtn'):''}</div>
    ${view==='search'?`<div class="searchbox glass">${icon('Search',23)}<input id="query" placeholder="片名、演员、导演或文件名" autocomplete="off" value="${html(query)}">${btn('clear','X','清空','','plain')}</div>`:''}
    ${view==='history'?'':`<div class="filterbar">${select('genre','全部类型')}${select('year','年份')}${select('watch','观看状态')}${select('rating','评分')}${btn('clear','RotateCcw','重置筛选','','plain',17)}${select('sort','排序')}</div>`}
    <div id="grid" class="${view==='history'?'history':''}"></div><div id="more">${command('more','Plus','加载更多')}</div></div>`;
}
function details(f){
  const items=episodes(f);
  if(f.episode&&!items.some(x=>x.season===season))season=f.season;
  const chosen=items.filter(x=>x.season===season),active=focusItem(f,f.episode?season:null);
  const summary=seasonSummary(chosen);
  const section=f.episode?`<div class="sectionline"><h2>剧集</h2>${command('seasons','ChevronDown',season?`第 ${season} 季`:'特别篇',f.id,'pill glass select')}
    <span class="seasonProgress">${icon('CirclePlay',15)}已看 ${summary.seen} / ${summary.count} 集</span></div>
    ${summary.gaps?`<div class="gaps">${icon('CircleAlert',15)}<span>本地缺少第 ${html(summary.gaps)} 集</span></div>`:''}
    <div class="episodes">${chosen.map(x=>`<div class="ep ${x.id===active.id?'current':''}"><button class="epplay" data-do="play" data-id="${x.id}"><div class="epstill">${picture(x.still||art(x),'',true)}${icon('Play',21)}<div class="progress"><i style="width:${progress(x)}%"></i></div></div>
    <div><b>第 ${x.episode} 集　${html(x.episodeTitle)}</b><p>${html(x.episodePlot||x.path.split('\\').at(-1))}</p><small>${x.missing?unavailable(x):historyOf(x)?.watched?'已看完':progress(x)?`已看 ${time(historyOf(x).position)}`:length(x.duration)}</small></div></button>${btn('context','Ellipsis','更多',x.id,'plain')}</div>`).join('')}</div>`:'';
  const source=f.source+(f.bangumi?' · Bangumi':'')+(f.source==='TMDB'&&f.retry?' · 部分资料待更新':'');
  const facts=[['导演',f.director],[f.genres?.includes('动画')?'配音':'主演',f.cast],['片源',f.id==='demo'?'Blender Foundation · CC BY 3.0':[active.codec,active.width?`${active.width} × ${active.height}`:'',active.range,fmtSize(active.size)].filter(Boolean).join(' · ')],['音频',active.audio],['文件',active.path],['资料',f.id==='demo'?'':source]];
  const photos=scenes(f),people=album(f).people||[];
  const cast=people.length?row(f.genres?.includes('动画')?'配音阵容':'演员阵容',people.map(p=>`<button data-do="person" data-id="${html(p.name)}" class="actor"><div>${p.photo?picture(p.photo,'',true):html(p.name[0])}</div><b>${html(p.name)}</b><span>${html(p.role)}</span></button>`).join('')):'';
  const gallery=photos.length>1?row('剧照',photos.map((src,i)=>`<button class="tile scene" data-do="gallery" data-id="${i}" aria-label="剧照 ${i+1}"><div class="image">${picture(src,'',true)}<i>${icon('Expand',20)}</i></div></button>`).join('')):'';
  return `<div class="detailback">${btn('back','ChevronLeft','返回')}</div>`+hero(f,true)+`<div class="details"><div><h2>剧情简介</h2><p class="plot">${html(f.plot||'暂无简介')}</p>
    ${f.id!=='demo'?command('edit','Pencil','编辑资料',chosen[0]?.id||f.id,'textbtn'):''}</div>
    <dl>${facts.filter(x=>x[1]).map(([a,b])=>`<div><dt>${a}</dt><dd>${html(b)}</dd></div>`).join('')}</dl></div>${cast}${gallery}${section?`<div class="seasonList">${section}</div>`:''}${isDemo()?chaptersRow():''}`;
}
const switches={scan:'自动扫描与目录监听',hardware:'优先硬件解码',motion:'界面动效',resume:'自动续播',autoplay:'自动连播下一集',segments:'片头片尾跳过提示',rotate:'背景轮换',contrast:'增强对比度',online:'在线补全',sample:'空片库时显示样片'};
const enabled=id=>state.options[id]?state.options[id]==='on':!['online','contrast'].includes(id);
function setting(sym,label,control,sub=''){
  return `<div class="setting">${icon(sym,21)}<div class="label">${html(label)}${sub?`<small>${html(sub)}</small>`:''}</div>${control}</div>`;
}
function toggle(sym,id){return setting(sym,switches[id],`<button class="switch ${enabled(id)?'on':''}" role="switch" aria-checked="${enabled(id)}" aria-label="${switches[id]}" data-do="toggle" data-id="${id}"><i></i></button>`)}
function settings(){
  return `<div class="inner settings"><div class="heading">${btn('back','ChevronLeft','返回')}<h1>设置</h1></div>
    <div class="settingscols"><div><h2>媒体目录</h2>
    ${state.roots.map((r,i)=>setting('Folder',r,btn('remove','Trash2','移除目录',i,'plain',18),(state.offline?.includes(r)?'目录离线 · ':'')+state.films.filter(x=>x.root===r).length+' 个视频')).join('')}
    <div class="manage">${command('add','FolderPlus','添加目录','','pill primary')}${state.roots.length?command(status?'cancel':'scan',status?'X':'RefreshCw',status?'取消扫描':'立即扫描'):''}</div>
    ${toggle('FolderSync','scan')}<h2>影视资料</h2>
    ${setting('Database','TMDB API Key',command('key','Pencil',state.hasKey?'修改':'配置','','glass pill select'),state.hasKey?'已配置':'未配置')}
    ${toggle('Cloud','online')}${state.hasKey&&enabled('online')?setting('Image','资料与图片',btn('retry','RefreshCw','重新补全','','plain'),state.options.syncIssue||state.films.filter(x=>x.source==='TMDB').length+' 个视频已匹配'):''}</div>
    <div><h2>播放</h2>${toggle('CirclePlay','resume')}${toggle('SkipForward','autoplay')}${toggle('Zap','segments')}${toggle('MonitorPlay','hardware')}
    ${setting('Captions','文本字幕',command('style','ChevronDown',subtitleStyles[+state.options.subtitleStyle||0],'','glass pill select'))}<h2>外观</h2>
    ${setting('House','首页栏目',btn('layout','SlidersHorizontal','自定义首页','','plain'))}
    ${setting('LayoutGrid','海报大小',`<div class="segments glass">${['小','中','大'].map((s,i)=>`<button class="${+(state.options.scale||1)===i?'on':''}" data-do="scale" data-id="${i}">${s}</button>`).join('')}</div>`)}
    ${toggle('Sparkles','motion')}${toggle('Image','rotate')}${toggle('Eye','contrast')}${toggle('Film','sample')}
    ${setting('HardDrive','片库维护',btn('maintenance','ChevronRight','片库维护','','plain'))}
    ${setting('Info','映屿',btn('about','ChevronRight','关于映屿','','plain'),'1.5.2')}</div></div></div>`;
}
const subtitleStyles=['标准白','小号白','大号白','暖黄色','半透明黑底'];
let rotateTimer;
function atmosphere(){
  clearInterval(rotateTimer);
  const subject=view==='detail'?byId.get(detail):view==='home'?featured()[feature]:null;
  const hero=$('.hero');
  if(!hero||!subject)return;
  const photos=[...new Set([art(subject),...album(subject).backs||[]].filter(Boolean))];
  let i=0;
  const tint=url=>{
    $('#ambient').style.backgroundImage=`url("${url}")`;
    hero.style.setProperty('--tint',`url("${url}")`);
  };
  if(photos.length)tint(photos[0]);
  if(!enabled('motion')||!enabled('rotate')||photos.length<2)return;
  rotateTimer=setInterval(()=>{
    if(document.hidden||modal||!hero.isConnected||hero.getBoundingClientRect().bottom<160||hero.getBoundingClientRect().top>innerHeight)return;
    const previous=hero.querySelector('.backdrop'),image=new Image();
    const src=photos[++i%photos.length];
    image.onload=()=>{
      if(!hero.isConnected)return;
      image.className='backdrop crossfade';image.alt='';previous.after(image);tint(src);
      setTimeout(()=>previous.remove(),1300);
    };
    image.src=src;
  },11000);
}
function render(reset=false){
  if(view==='detail'&&!byId.has(detail))view='home';
  const y=reset?0:page.scrollTop, positions=$$('.rail').map(x=>x.scrollLeft);
  document.body.classList.toggle('quiet',!enabled('motion'));
  document.body.classList.toggle('contrast',enabled('contrast'));
  document.documentElement.style.setProperty('--poster',[132,164,202][+(state.options.scale||1)]+'px');
  const img=art(byId.get(detail)||all[0]||demo);
  $('#ambient').style.backgroundImage=img?`url("${img}")`:'';
  const focused=document.activeElement?.id==='query';
  page.innerHTML=view==='home'?home():view==='detail'?details(byId.get(detail)):view==='settings'?settings():browse();
  if($('#grid'))results();
  if(view==='search'&&(reset||focused))$('#query').focus({preventScroll:true});
  page.scrollTop=y;
  if(!reset)$$('.rail').forEach((r,i)=>r.scrollLeft=positions[i]||0);
  header();updateRails();atmosphere();
}
function go(to,id='',back=false){
  if(to===view&&to!=='detail'){page.scrollTo({top:0,behavior:'smooth'});return}
  closePopup();
  const previous=back?sequence.pop():null;
  if(!back){
    sequence.push({view,detail,season,query,filter:{...filter},more,y:page.scrollTop,rails:$$('.rail').map(r=>r.scrollLeft)});
    if(sequence.length>32)sequence.shift();
  }
  if(previous){({view,detail,season,query,filter,more}=previous)}
  else{view=to;detail=id;query='';resetFilter();season=byId.has(id)?focusItem(byId.get(id)).season:1}
  render(true);
  if(previous){page.scrollTop=previous.y;$$('.rail').forEach((r,i)=>r.scrollLeft=previous.rails[i]||0)}
  if(enabled('motion'))page.animate([{opacity:.45,transform:`translateY(${back?-6:10}px)`},{opacity:1,transform:'none'}],{duration:300,easing:'cubic-bezier(.2,.7,.2,1)'});
}
function resetFilter(){filter={genre:'',year:'',watch:'',sort:'最近加入',rating:''};more=60}
function updateRails(){for(const r of $$('.rail')){const arrows=r.previousElementSibling.querySelector('.rowarrows');arrows.hidden=r.scrollWidth<=r.clientWidth+2;arrows.firstElementChild.disabled=r.scrollLeft<1;arrows.lastElementChild.disabled=r.scrollLeft+r.clientWidth>=r.scrollWidth-2}}
