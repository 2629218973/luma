'use strict';
let popupActions=[],lastFocus,searchTimer;
const launch=$('#launch');
let launchScheduled=false;
async function startLaunch(){
  if(launchScheduled)return;
  launchScheduled=true;
  // Decode local artwork under the native cover. Missing or slow art must not block entry.
  const images=[...launch.querySelectorAll('img'),$('.hero img.backdrop')].filter(Boolean);
  await Promise.race([Promise.allSettled(images.map(img=>img.decode())),new Promise(done=>setTimeout(done,320))]);
  // The first compositor frame can stall on a new WebView profile. Keep the
  // native animation running until frames flow, bounded for low refresh rates.
  let previous,stable=0,frames=0;
  function composed(t){
    stable=previous!==undefined&&t-previous<35?stable+1:0;previous=t;
    if(stable<5&&++frames<12)requestAnimationFrame(composed);
    else post('painted');
  }
  requestAnimationFrame(composed);
}
function finishLaunch(animated){
  if(!launch.isConnected)return;
  if(!animated||!enabled('motion')||matchMedia('(prefers-reduced-motion:reduce)').matches){launch.remove();return}
  const mark=$('.signature'),brand=$('.brand'),from=mark.getBoundingClientRect(),to=brand.getBoundingClientRect();
  const x=to.x+to.width/2-from.x-from.width/2,y=to.y+to.height/2-from.y-from.height/2;
  const fly=brand.querySelector('img').offsetWidth>0;
  const timing={duration:370,fill:'both'};
  mark.animate([{transform:'none'},{transform:fly?`translate(${x}px,${y}px) scale(${to.width/(from.width*.592075)})`:'scale(.94)'}],{...timing,easing:'cubic-bezier(.58,.01,.17,1)'});
  launch.animate([{opacity:.992},{opacity:.94,offset:.23},{opacity:0}],{...timing,easing:'ease-in-out'}).finished.then(()=>launch.remove());
}
launch.onclick=()=>launch.remove();
function closePopup(){popup.innerHTML='';popupActions=[];popup.className=''}
function menu(anchor,items){
  const box=anchor.getBoundingClientRect();
  popup.className='pane';popupActions=items.map(x=>x[2]);
  popup.innerHTML=items.map(([name,label,_,on],i)=>`<button data-do="choice" data-id="${i}" class="${on?'active':''}">${name?icon(name,17):''}${html(label)}${on?icon('Check',15):''}</button>`).join('');
  popup.style.left=Math.min(innerWidth-popup.offsetWidth-14,Math.max(12,box.left))+'px';
  popup.style.top=(box.bottom+popup.offsetHeight+14<innerHeight?box.bottom+7:Math.max(12,box.top-popup.offsetHeight-7))+'px';
}
function context(b,f){
  const opts=[['Heart',fav(f)?'取消收藏':'收藏',()=>post('star',f.group,'',+!fav(f))],['Eye',historyOf(f)?.watched?'标记为未看':'标记已看',()=>post('watched',f.id,'',+!historyOf(f)?.watched)]];
  if(!f.missing)opts.unshift(['RotateCcw','从头播放',()=>post('play',f.id)]);
  if(historyOf(f))opts.push(['History','移除观看记录',()=>post('forget',f.id)]);
  if(f.id!=='demo') opts.push(['Image','更换海报',()=>posters(f)],['Pencil','编辑资料',()=>dialog('edit',f.id)]);
  else opts.push(['Info','样片来源',()=>dialog('about')]);
  menu(b,opts);
}
function filterMenu(b,name){
  const choices={genre:[...new Set(all.flatMap(genres))].sort(),year:[...new Set(all.map(f=>f.year).filter(Boolean))].sort((a,b)=>b-a),watch:['未观看','观看中','已看完'],rating:['6 分以上','7 分以上','8 分以上','9 分以上'],sort:['最近加入','评分最高','片名顺序','发行年份']}[name];
  if(name!=='sort')choices.unshift('');
  menu(b,choices.map(value=>['',value||'全部',()=>{filter[name]=value;more=60;render()},filter[name]===value]));
}
function dismiss(){modal='';overlay.innerHTML='';lastFocus?.focus({preventScroll:true})}
function editLayout(){
  modal='layout';lastFocus=document.activeElement;
  overlay.innerHTML=`<section class="pane arranger"><header><h2>自定义首页</h2>${btn('dismiss','X','取消','','plain')}</header>
    <div id="arrange"></div><footer>${command('resetHome','RotateCcw','恢复默认','','textbtn')}${command('saveHome','Check','完成','','primary pill')}</footer></section>`;
  const pane=overlay.firstElementChild,list=$('#arrange');
  function draw(parts){
    list.innerHTML=parts.map(({key,on})=>`<div class="part" data-key="${key}"><span class="grip" draggable="true" data-tip="拖动排序">${icon('Menu',17)}</span>${icon(homeParts[key][0],19)}<b>${homeParts[key][1]}</b>
      ${btn('up','ChevronUp','上移','','plain',17)}${btn('down','ChevronDown','下移','','plain',17)}
      <button role="switch" aria-label="${homeParts[key][1]}" data-do="showPart" aria-checked="${on}" class="switch ${on?'on':''}"><i></i></button></div>`).join('');
    sync();
  }
  function sync(){
    for(const item of list.children){
      item.querySelector('[data-do=up]').disabled=item===list.firstElementChild;
      item.querySelector('[data-do=down]').disabled=item===list.lastElementChild;
    }
    pane.querySelector('[data-do=saveHome]').disabled=!list.querySelector('.on');
  }
  function move(item,anchor){
    if(item===anchor||item.nextElementSibling===anchor)return;
    const tops=new Map([...list.children].map(el=>[el,el.offsetTop]));
    list.insertBefore(item,anchor);sync();
    if(enabled('motion'))for(const [el,y] of tops)el.animate([{transform:`translateY(${y-el.offsetTop}px)`},{transform:'none'}],{duration:200,easing:'ease-out'});
  }
  let dragging=null;
  list.ondragstart=e=>{
    dragging=e.target.closest('.part');if(!dragging)return;
    hideTip();e.dataTransfer.effectAllowed='move';e.dataTransfer.setData('text/plain',dragging.dataset.key);
    e.dataTransfer.setDragImage(dragging,18,22);dragging.classList.add('moving');
  };
  list.ondragover=e=>{
    if(!dragging)return;
    e.preventDefault();e.dataTransfer.dropEffect='move';
    const anchor=[...list.children].find(el=>el!==dragging&&e.clientY<list.getBoundingClientRect().top+el.offsetTop+el.offsetHeight/2);
    move(dragging,anchor||null);
  };
  list.ondrop=e=>e.preventDefault();
  list.ondragend=()=>{dragging?.classList.remove('moving');dragging=null};
  pane.onclick=e=>{
    const button=e.target.closest('button');if(!button)return;
    const item=button.closest('.part'),action=button.dataset.do;
    if(action!=='dismiss')e.stopPropagation();
    if(action==='showPart'){button.setAttribute('aria-checked',button.classList.toggle('on'));sync()}
    if(action==='up'||action==='down'){
      move(item,action==='up'?item.previousElementSibling:item.nextElementSibling?.nextElementSibling||null);
      (button.disabled?item.querySelector('.switch'):button).focus();
    }
    if(action==='resetHome')draw(homeLayout(defaultLayout));
    if(action==='saveHome'){
      const value=[...list.children].map(el=>(el.querySelector('.on')?'':'-')+el.dataset.key).join(',');
      dismiss();post('option','homeLayout',value);if(view==='home')page.scrollTop=0;
    }
  };
  draw(homeLayout());pane.querySelector('button').focus();
}
let slide=0;
function lightbox(i){
  if(!modal)lastFocus=document.activeElement;
  const photos=scenes(byId.get(detail));
  slide=(i+photos.length)%photos.length;modal='gallery';
  overlay.innerHTML=`<div class="lightbox">${btn('prevPic','ChevronLeft','上一张')}${picture(photos[slide])}${btn('nextPic','ChevronRight','下一张')}${btn('dismiss','X','关闭')}<small>${slide+1} / ${photos.length}</small></div>`;
  overlay.querySelector('[data-do=dismiss]').focus({preventScroll:true});
}
function posters(f){
  const list=album(f).posters;
  if(!list?.length){post('poster',f.id);return}
  lastFocus=document.activeElement;modal='posters';
  overlay.innerHTML=`<div class="picker pane"><header><h2>选择海报</h2>${btn('dismiss','X','关闭','','plain')}</header><div>${list.map((url,i)=>`<button data-do="pick" aria-label="海报 ${i+1}" data-id="${f.id}" data-index="${i}" class="${url===f.poster?'picked':''}">${picture(url)}${url===f.poster?icon('Check'):''}</button>`).join('')}</div>${command('localPoster','FolderOpen','从本地选择',f.id)}</div>`;
}
document.addEventListener('error',e=>{if(e.target.classList?.contains('wordmark'))e.target.remove()},true);
function maintenance(data){
  if(view!=='settings'||(modal&&modal!=='maintenance'))return;
  if(!modal)lastFocus=document.activeElement;
  modal='maintenance';
  const {point,previous,size}=data;
  const amount=size>1048576?`${(size/1048576).toFixed(1)} MB`:size>0?`${Math.ceil(size/1024)} KB`:'0 KB';
  overlay.innerHTML=`<section class="pane arranger maintenance"><header><h2>片库维护</h2>${btn('dismiss','X','关闭','','plain')}</header>
    ${setting('Database','数据库恢复点',btn('savePoint','Plus','创建恢复点','','plain')+(point?btn('restorePoint','History','恢复片库','','plain'):''),point||'尚未创建')}
    ${previous?setting('RotateCcw','恢复前的片库',btn('undoRestore','RotateCcw','撤销恢复','','plain'),previous):''}
    ${setting('HardDrive','播放缓存',size?btn('clearCache','Trash2','清理播放缓存','','plain'):'',amount)}
    <form hidden><p></p><footer><button type="button" class="pill glass">取消</button><button class="pill primary" type="submit">确认</button></footer></form></section>`;
  const pane=overlay.firstElementChild,form=pane.querySelector('form');
  const prompts={savePoint:point?'以当前数据库替换上次的恢复点？':'为当前片库创建本地数据库恢复点？',
    restorePoint:'将索引、播放记录、收藏和设置恢复至 '+point+'？当前数据库将另行保留。',
    undoRestore:'将数据库回退到 '+previous+'？此后的更改将丢失。',clearCache:'清理时间轴缩略图与片头片尾分析缓存？视频和影视资料不受影响。'};
  pane.onclick=e=>{
    const action=e.target.closest('button')?.dataset.do;
    if(!Object.hasOwn(prompts,action))return;
    e.stopPropagation();hideTip();form.hidden=false;
    form.querySelector('p').textContent=prompts[action];
    form.querySelector('[type=button]').onclick=()=>{form.hidden=true};
    form.onsubmit=ev=>{ev.preventDefault();form.hidden=true;post(action)};
    form.querySelector('[type=button]').focus();
  };
}
function dialog(type,id=''){
  modal=type;lastFocus=document.activeElement;
  let title,content,label='保存',submit;
  const field=(id,label,value='',attrs='')=>`<label>${label}<input name="${id}" value="${html(value)}" ${attrs}></label>`;
  if(type==='key'){
    title='TMDB API Key';content=field('key','API 密钥（v3）或读取令牌（v4）','','type="password" required autocomplete="off" maxlength="2048"');
    if(state.hasKey)content+=command('deleteKey','Trash2','移除密钥','','textbtn danger');
    submit=data=>post('key','',data.key);
  }else if(type==='remove'){
    const root=state.roots[+id];title='移除媒体目录？';content=`<p>${html(root)}</p><p>此目录的影片将从片库移除。原始文件和播放记录保留。</p>`;label='移除';submit=()=>post('remove','',root);
  }else if(type==='about'){
    title='映屿 1.5.2';label='完成';content='<p>© Blender Foundation · Sintel (2010)<br>durian.blender.org · CC BY 3.0<br>预告片及截帧，部分画面经裁剪、翻转与调色。</p><p>Lucide · LibVLC · LibVLCSharp · SQLite · WebView2</p><p>This product uses the TMDB API but is not endorsed or certified by TMDB.</p>';submit=()=>{};
  }else{
    const f=byId.get(id);title='编辑资料';
    content=field('name','片名',f.title,'required maxlength="180"')+`<div class="pair">${field('year','年份',f.year||'','type="number" min="1800" max="2200"')}${field('rating','评分',f.rating||'','type="number" min="0" max="10" step="any"')}</div>`+
      field('genres','类型',f.genres)+field('director','导演',f.director)+field('cast','主演',f.cast)+`<label>简介<textarea name="plot">${html(f.plot)}</textarea></label>`+field('tmdb','TMDB 编号',f.tmdb,'pattern="[0-9]+"');
    if(f.episode){
      const attrs='type="number" required min="0" max="999"';
      content+=`<div class="pair">${field('season','本地季号',f.season,attrs+(f.numbered?'':' readonly'))}${field('remote','TMDB 季号',f.remoteSeason??f.season,attrs)}</div>`;
    }
    submit=d=>window.chrome.webview.postMessage({action:'edit',id,text:d.name,value:+d.year,plot:d.plot,cast:d.cast,genres:d.genres,director:d.director,rating:+d.rating,tmdb:d.tmdb,season:d.season,remote:d.remote});
  }
  overlay.innerHTML=`<form class="dialog pane"><h2>${title}</h2>${content}<footer>${type==='about'?'':`<button type="button" data-do="dismiss" class="pill glass">取消</button>`}<button type="submit" class="primary pill">${label}</button></footer></form>`;
  const form=overlay.firstElementChild;
  if(form.elements.season)form.elements.season.oninput=()=>{form.elements.remote.value=form.elements.season.value};
  form.onsubmit=e=>{e.preventDefault();submit(Object.fromEntries(new FormData(form)));dismiss()};
  form.querySelector('input,button')?.focus({preventScroll:true});
}
function statusView(s){
  const task=$('#task');
  if(!s){task?.remove();return}
  if(!task)document.body.insertAdjacentHTML('beforeend',`<aside id="task">${icon('LoaderCircle',17)}<span></span>${btn('cancel','X','取消','','plain',15)}</aside>`);
  $('#task span').textContent=s.phase+(s.total?`  ${Math.min(s.total,s.count+1)} / ${s.total}`:'');
}
function hideTip(){clearTimeout(tipTimer);$('#tip').textContent=''}
document.addEventListener('pointermove',e=>{
  if(!enabled('motion'))return;
  const region=e.target.closest('.glass,.pane');if(!region)return;
  const r=region.getBoundingClientRect();
  region.style.setProperty('--lightX',`${e.clientX-r.left}px`);
  region.style.setProperty('--lightY',`${e.clientY-r.top}px`);
},{passive:true});
document.addEventListener('pointerover',e=>{
  const b=e.target.closest('[data-tip]');if(!b||b.contains(e.relatedTarget))return;
  hideTip();tipTimer=setTimeout(()=>{if(!b.isConnected)return;const t=$('#tip'),r=b.getBoundingClientRect();t.textContent=b.dataset.tip;t.style.top=(r.bottom+40<innerHeight?r.bottom+8:r.top-36)+'px';t.style.left=Math.min(innerWidth-t.offsetWidth/2-5,Math.max(r.x+r.width/2,t.offsetWidth/2+5))+'px'},520);
});
document.addEventListener('pointerout',e=>{const b=e.target.closest('[data-tip]');if(b&&!b.contains(e.relatedTarget))hideTip()});
document.addEventListener('click',e=>{
  hideTip();const b=e.target.closest('button');
  if(e.target===overlay){dismiss();return}
  if(b?.dataset.do==='choice'){const fn=popupActions[+b.dataset.id];closePopup();fn?.();return}
  closePopup();if(!b?.dataset.do)return;
  const {do:a,id}=b.dataset,f=byId.get(id);
  if(a==='deleteKey'||a==='dismiss')e.preventDefault();
  switch(a){
    case 'choice':break;
    case 'nav':go(id);break;
    case 'movie':case 'series':case 'history':case 'films':case 'search':case 'settings':case 'favorites':go(a);break;
    case 'layout':editLayout();break;
    case 'detail':go(a,id);break;
    case 'jumpEpisodes':$('.seasonList')?.scrollIntoView({behavior:enabled('motion')?'smooth':'instant'});break;
    case 'back':go('home','',true);break;
    case 'star':post(a,f.group,'',+!fav(f));break;
    case 'play':post('play',id,'',-1);break;
    case 'chapter':post('play','demo','',chapters[+id][1]);break;
    case 'context':context(b,f);break;
    case 'seasons':menu(b,[...new Set(episodes(f).map(x=>x.season))].map(s=>['',s?`第 ${s} 季`:'特别篇',()=>{season=s;render()},season===s]));break;
    case 'feature':feature=+id;render();break;
    case 'style':menu(b,subtitleStyles.map((name,i)=>['',name,()=>post('option','subtitleStyle',String(i)),i===(+state.options.subtitleStyle||0)]));break;
    case 'person':go('search');query=id;render();break;
    case 'gallery':lightbox(+id);break;
    case 'nextPic':case 'prevPic':lightbox(slide+(a==='nextPic'?1:-1));break;
    case 'pick':post('choosePoster',id,album(f).posters[b.dataset.index]);dismiss();break;
    case 'localPoster':dismiss();post('poster',id);break;
    case 'left':case 'right':{const rail=b.closest('.row').querySelector('.rail');rail.scrollBy({left:(a==='left'?-1:1)*rail.clientWidth*.81,behavior:enabled('motion')?'smooth':'instant'});break}
    case 'filter':filterMenu(b,id);break;
    case 'clear':resetFilter();query='';render();break;
    case 'more':more+=60;results();break;
    case 'toggle':if(id==='online'&&!state.hasKey)dialog('key');else post('option',id,enabled(id)?'off':'on');break;
    case 'scale':post('option','scale',id);break;
    case 'key':case 'about':case 'remove':case 'edit':dialog(a,id);break;
    case 'dismiss':dismiss();break;
    case 'deleteKey':dismiss();post('key');break;
    default:post(a);
  }
});
document.addEventListener('input',e=>{
  if(e.target.id==='query'){
    query=e.target.value;more=60;clearTimeout(searchTimer);searchTimer=setTimeout(()=>{if($('#query'))results()},90);
  }
});
document.addEventListener('keydown',e=>{
  if(launch.isConnected){launch.remove();if(e.key==='Escape')return}
  if(modal==='gallery'&&['ArrowLeft','ArrowRight'].includes(e.key)){lightbox(slide+(e.key==='ArrowLeft'?-1:1));return}
  if(e.key==='Escape'){
    if(popup.childElementCount){closePopup();return}
    if(modal){dismiss();return}
    if(!pstate&&view!=='home'){go('home','',true);return}
  }
  if(modal)return;
  if(e.ctrlKey&&e.key.toLowerCase()==='k'){e.preventDefault();go('search');$('#query')?.select()}
  if(e.altKey&&e.key==='ArrowLeft')go('home','',true);
});
page.addEventListener('scroll',()=>{topbar.classList.toggle('solid',page.scrollTop>36);hideTip();closePopup()});
page.addEventListener('scroll',e=>{if(e.target.classList.contains('rail'))updateRails()},true);
window.addEventListener('resize',()=>{header();closePopup();updateRails()});
window.chrome.webview.addEventListener('message',({data:{type,data}})=>{
  if(type==='library'){
    state=data;index();render();
    startLaunch();
  }else if(type==='reveal'){
    finishLaunch(data);
  }else if(type==='opening'){
    showOpening(data);
  }else if(type==='favorite'){
    state.favorites=state.favorites.filter(x=>x!==data.id);
    if(data.on)state.favorites.push(data.id);
    likedGroups=new Set(state.favorites);
    if(view==='favorites')results();
    else if(view==='home'&&!isDemo()){
      if(homeLayout().some(x=>x.key==='liked'&&x.on))render();
    }
    for(const b of $$('.heart')){
      const f=byId.get(b.dataset.id);if(!f)continue;
      b.classList.toggle('on',fav(f));b.dataset.tip=fav(f)?'取消收藏':'收藏';b.setAttribute('aria-label',b.dataset.tip);
    }
  }else if(type==='maintenance')maintenance(data);
  else if(type==='added'){view='home';sequence=[];feature=0}
  else if(type==='notice'||type==='error')toast(data);
  else if(type==='status'){status=data;statusView(data);if(!status&&view==='settings')render()}
});
document.addEventListener('DOMContentLoaded',()=>{
  for(const [index,dir] of ['w','e','n','nw','ne','s','sw','se'].entries()){
    const edge=document.createElement('div');edge.className=dir;
    edge.onmousedown=e=>{if(e.button===0){e.preventDefault();post('edge','','',index+10)}};
    $('#edges').append(edge);
  }
  post('ready');
});
