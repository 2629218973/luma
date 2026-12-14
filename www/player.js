'use strict';
const stage=$('#player');
let hideControls,full=false,vidMenu='',scrubbing=false;
const ctrl=(id,n,label,cls='plain',size=19)=>btn('control',n,label,id,cls,size);
function playerEvent(type,data){
  if(type==='playing'){
    const f=byId.get(data.id); if(!f)return;
    releaseBoost();pstate={...data,f,segments:data.segments||[],volume:60,playing:true};vidMenu='';scrubbing=false;
    const openingSession=pstate;
    setTimeout(()=>{if(pstate===openingSession&&!pstate.video)showOpening(true)},400);
    stage.className='';
    stage.innerHTML=`<div class="playerhead"><div class="identity glass">${btn('stop','ChevronLeft','退出播放','','plain')}<b>${html(f.title)}</b>${f.episode?`<span>${episode(f)}</span>`:''}${ctrl('stats','Info','播放信息','plain',17)}</div><div class="window glass">${btn('min','Minus','最小化','','plain',15)}${btn('max','Square','最大化','','plain',13)}${btn('close','X','关闭','','plain',16)}</div></div>
      <div class="dock glass"><div class="seeker"><span id="pos">${time(data.target)}</span><input type="range" min="0" step="0.1" value="0" id="seek" aria-label="播放位置"><span id="duration">${time(data.duration)}</span></div>
      <div class="transport"><div>${ctrl('mute','Volume2','静音')}<input type="range" id="volume" aria-label="音量" value="60" min="0" max="100">${f.episode?ctrl('episodes','ListVideo','选集'):''}</div>
      <div class="center">${ctrl('back','RotateCcw','后退 10 秒')}${ctrl('pause','Pause','暂停','round glass',21)}${ctrl('forward','RotateCw','前进 10 秒')}${f.episode?ctrl('next','SkipForward','下一集'):''}</div>
      <div><button class="plain rate" data-do="control" data-id="rate" data-tip="倍速">1×</button>${ctrl('sub','Captions','字幕')}${ctrl('audio','AudioLines','音轨')}${ctrl('aspect','Expand','画面比例')}${ctrl('mini','PanelTop','小窗 / 还原')}${ctrl('full','Maximize','全屏')}</div></div></div><div class="glass" id="trackmenu"></div>
      <div id="preview" class="glass" hidden><img hidden alt=""><span></span></div><div id="boost" class="glass" hidden>${icon('Zap',16)} 3×</div><div id="cue" class="glass" hidden></div>`;
    $('#seek').onpointermove=previewAt;
    $('#seek').onpointerleave=clearPreview;
    $('#seek').max=data.duration;$('#seek').value=data.target;paint($('#seek'));
    $('#seek').oninput=e=>{scrubbing=true;$('#pos').textContent=time(+e.target.value);paint(e.target)};
    $('#seek').onchange=e=>{control('seek',+e.target.value);scrubbing=false;e.target.blur();wake()};
    $('#seek').onpointercancel=()=>{scrubbing=false;wake()};
    $('#volume').oninput=e=>{control('volume',+e.target.value);paint(e.target)};
    $('#volume').onchange=e=>e.target.blur();
    stage.tabIndex=-1;stage.focus({preventScroll:true});
    requestAnimationFrame(()=>{if(pstate){stage.focus({preventScroll:true});stage.classList.add('active')}});wake();
  }else if(type==='stopped'){
    showOpening(false);
    releaseBoost();stage.className='';stage.innerHTML='';clearTimeout(hideControls);hideTip();pstate=null;vidMenu='';scrubbing=false;full=false;
  }else if(type==='full'){full=data;stage.classList.toggle('fullscreen',full);wake()}
  else if(type==='mini'){stage.classList.toggle('mini',data);if(vidMenu)tracks(vidMenu);wake()}
  else if(type==='thumbnail'&&data.at===pstate?.at){const img=$('#preview img');img.onload=()=>{if(data.at===pstate?.at)img.hidden=false};img.src=data.url}
  else if(type==='segment'&&pstate)pstate.segments.push(data);
  else if(type==='movement'&&pstate)wake();
  else if(type==='diagnostics'&&pstate){pstate.stats=data;if(vidMenu==='stats')showStats()}
  else if(type==='tick'&&pstate){
    if(!pstate.video&&data.video>0)showOpening(false);
    const changed=pstate.playing!==data.playing;
    Object.assign(pstate,data);if(changed)wake();
    const {playing,pos,duration,volume,rate}=pstate;
    updateCue();
    if(!scrubbing){$('#pos').textContent=time(pos);$('#seek').max=duration;$('#seek').value=pos;paint($('#seek'))}
    $('#duration').textContent=time(duration);$('.rate').textContent=Number(rate.toFixed(2))+'×';
    if(volume>=0&&document.activeElement!==$('#volume')){$('#volume').value=volume;paint($('#volume'))}
    for(const [id,symbol,title] of [['pause',playing?'Pause':'Play',playing?'暂停':'继续播放'],['full',full?'Minimize':'Maximize',full?'退出全屏':'全屏'],['mute',volume===0?'VolumeX':'Volume2',volume===0?'取消静音':'静音']]){
      const b=stage.querySelector(`[data-id="${id}"]`);if(b.dataset.symbol!==symbol){b.dataset.symbol=symbol;b.innerHTML=icon(symbol,20);b.dataset.tip=title;b.setAttribute('aria-label',title)}
    }
  }
}
function paint(input){input.style.setProperty('--pct',100*input.value/Math.max(1,input.max)+'%')}
function wake(){
  if(!pstate)return;
  stage.classList.remove('immersive');
  clearTimeout(hideControls);
  if(pstate.playing)hideControls=setTimeout(()=>{
    if(!vidMenu&&!scrubbing&&pstate?.playing&&!$('input:active,button:active')){hideTip();clearPreview();stage.classList.add('immersive')}
    else wake();
  },2700);
}
function control(text,value=0){post('control','',text,value)}
function previewAt(e){
  if(!pstate?.duration||stage.classList.contains('mini')||vidMenu)return;
  const rect=$('#seek').getBoundingClientRect(),box=$('#preview');
  const at=Math.floor(Math.max(0,Math.min(pstate.duration-.3,(e.clientX-rect.left-6)/(rect.width-12)*pstate.duration)));
  box.hidden=false;box.style.left=Math.min(innerWidth-108,Math.max(108,e.clientX))+'px';
  $('#preview span').textContent=time(at);
  if(at!==pstate.at){pstate.at=at;$('#preview img').hidden=true;control('preview',at)}
}
function clearPreview(){if(pstate?.at==null)return;pstate.at=null;$('#preview').hidden=true;control('preview',-1)}
function updateCue(){
  const s=pstate,holder=$('#cue'),left=Math.ceil(s.duration-s.pos);
  const upcoming=s.autoplay&&s.playing&&left>0&&left<=10&&byId.get(s.next);
  const segment=s.segments.find(x=>s.pos>=x.start&&s.pos<x.end-2);
  holder.hidden=!!vidMenu||scrubbing||(!upcoming&&!segment);
  const key=upcoming?'next':segment?.kind||'';
  if(key!==holder.dataset.kind){
    holder.dataset.kind=key;
    holder.innerHTML=upcoming?`<button data-do="control" data-id="next">${icon('SkipForward',16)} 第 ${upcoming.episode} 集 · <span></span></button>${ctrl('cancelNext','X','取消连播')}`:
      segment?command('control','SkipForward',segment.kind==='intro'?'跳过片头':'跳过片尾','skip','pill'):'';
  }
  if(upcoming)holder.querySelector('span').textContent=left+' 秒';
  s.skipTo=segment?.end;
}
function episodePanel(holder){
  holder.classList.add('episodePanel');
  holder.innerHTML=`<header><b>选集</b>${ctrl('episodes','X','关闭')}</header><div class="queue"></div>`;
  const queue=holder.lastElementChild;
  queue.addEventListener('error',e=>{if(e.target.tagName==='IMG')e.target.replaceWith(document.createTextNode(''))},true);
  for(const f of episodes(pstate.f)){
    const item=document.createElement('button');item.disabled=f.missing;item.classList.toggle('selected',f.id===pstate.id);
    item.innerHTML=`<div>${picture(f.still||art(f),'',true)}<span class="progress"><i style="width:${progress(f)}%"></i></span></div><section><small>${episode(f)} · ${f.missing?'文件缺失':f.id===pstate.id?'正在播放':historyOf(f)?.watched?'已看完':time(f.duration)}</small><b>${html(f.episodeTitle||f.title)}</b></section>`;
    item.onclick=()=>{tracks('episodes');if(f.id!==pstate.id)post('play',f.id,'',-1)};queue.append(item);
  }
  queue.querySelector('.selected')?.scrollIntoView({block:'center'});
}
function showStats(){
  const {stats:s,f}=pstate;
  const entries=[['画面',[f.width?`${f.width} × ${f.height}`:quality(f),f.codec,f.range].filter(Boolean).join(' · ')],['音频',f.audio],['解码',s?.decoder||'检测中'],['已显示',s?`${s.shown} 帧`:'…'],['丢帧',s?`${s.lost} 帧`:'…']];
  $('#trackmenu dl').innerHTML=entries.filter(x=>x[1]).map(([a,b])=>`<dt>${a}</dt><dd>${html(b)}</dd>`).join('');
}
function tracks(kind){
  wake();
  clearPreview();
  vidMenu=vidMenu===kind?'':kind;
  const holder=$('#trackmenu');holder.innerHTML='';holder.classList.remove('episodePanel','statsPanel');$('#cue').hidden=true;
  if(!vidMenu)return;
  if(kind==='stats'){
    holder.classList.add('statsPanel');holder.innerHTML=`<header><b>播放信息</b>${ctrl('stats','X','关闭')}</header><dl></dl>`;showStats();return;
  }
  if(kind==='episodes'){episodePanel(holder);return}
  const items=kind==='aspect'?['原始比例','16:9','4:3','2.39:1'].map((name,id)=>({id,name})):kind==='rate'?[.5,.75,1,1.25,1.5,1.75,2].map(x=>({id:x,name:x+'×'})):kind==='audio'?pstate.tracks||[]:[{id:-1,name:'关闭字幕'},...pstate.subs||[],{id:'file',name:'载入字幕'}];
  if(!items.length){toast('没有可选音轨');vidMenu='';return}
  const cancel=document.createElement('button');cancel.innerHTML=icon('X',18);cancel.setAttribute('aria-label','关闭');cancel.onclick=()=>tracks(kind);holder.append(cancel);
  for(const item of items){const b=document.createElement('button');b.textContent=item.name;b.className=pstate[kind]===item.id?'selected':'';
    b.onclick=()=>{if(kind==='aspect')pstate.aspect=item.id;item.id==='file'?control('subtitle'):control(kind,item.id);tracks(kind)};holder.append(b)}
}
let vol=60;
function playerAction(_,id){
  if(!pstate)return;
  wake();
  if(['sub','audio','rate','aspect','episodes','stats'].includes(id)){tracks(id);return}
  if(vidMenu)tracks(vidMenu);
  if(id==='pause')control('pause');
  if(id==='mute'){if(pstate.volume>0)vol=pstate.volume;control('volume',pstate.volume?0:vol)}
  if(id==='back'||id==='forward')control('seek',(pstate.pos||0)+(id==='back'?-10:10));
  if(id==='full')post('full');
  if(id==='mini')post('mini');
  if(id==='cancelNext'){pstate.autoplay=false;control('cancelNext');updateCue()}
  if(id==='skip'&&pstate.skipTo){control('seek',pstate.skipTo);$('#cue').hidden=true}
  if(id==='next'){
    const next=nextLocal(pstate.f);
    if(next)post('play',next.id,'',-1);
    else if(episodes(pstate.f).some(x=>x.season===pstate.f.season&&x.episode>pstate.f.episode))toast(`本地缺少第 ${pstate.f.episode+1} 集`);
    else toast('本季暂无下一集');
  }
}
function playerKeys(e){
  if(e.code==='KeyI'&&!e.repeat&&!stage.classList.contains('mini')){playerAction(null,'stats');return}
  if(e.key==='Escape'){if(vidMenu)tracks(vidMenu);else post(stage.classList.contains('mini')?'mini':full?'full':'stop');return}
  if(e.code==='ArrowRight'){e.preventDefault();if(!e.repeat)holdBoost('key');return}
  const key=({Space:'pause',ArrowLeft:'back',ArrowRight:'forward',KeyF:'full',KeyM:'mute',KeyS:'sub',KeyA:'audio'})[e.code];
  if(key){e.preventDefault();playerAction(null,key)}
}
let holdTimer,held='',restoreRate=0;
function holdBoost(source){
  if(held||!pstate)return;
  held=source;
  holdTimer=setTimeout(()=>{if(!pstate?.playing)return;restoreRate=pstate.rate||1;control('rate',3);$('#boost').hidden=false},380);
}
function releaseBoost(short=false){
  clearTimeout(holdTimer);
  if(restoreRate&&pstate){control('rate',restoreRate);$('#boost').hidden=true}
  else if(short&&held==='key')playerAction(null,'forward');
  held='';restoreRate=0;
}
stage.addEventListener('pointerdown',e=>{if(e.target===stage&&e.button===0&&!vidMenu)holdBoost('mouse')});
window.addEventListener('pointerup',()=>{if(held==='mouse')releaseBoost()});
window.addEventListener('pointercancel',()=>releaseBoost());
window.addEventListener('keyup',e=>{if(e.code==='ArrowRight'&&held==='key')releaseBoost(true)});
window.addEventListener('blur',()=>releaseBoost());
function hideTip(){clearTimeout(tipTimer);$('#tip').textContent=''}
document.addEventListener('pointermove',e=>{
  wake();
  const pane=e.target.closest('.glass');if(!pane||document.body.classList.contains('quiet'))return;
  const r=pane.getBoundingClientRect();
  pane.style.setProperty('--lightX',`${e.clientX-r.left}px`);pane.style.setProperty('--lightY',`${e.clientY-r.top}px`);
},{passive:true});
stage.addEventListener('pointerover',e=>{
  const b=e.target.closest('[data-tip]');if(!b||b.contains(e.relatedTarget))return;
  hideTip();tipTimer=setTimeout(()=>{
    if(!b.isConnected)return;
    const r=b.getBoundingClientRect(),tip=$('#tip');tip.textContent=b.dataset.tip;
    tip.style.top=(b.closest('.dock')?$('.dock').getBoundingClientRect().top-35:r.bottom+10)+'px';
    tip.style.left=Math.max(45,Math.min(innerWidth-45,r.x+r.width/2))+'px';
  },480);
});
stage.addEventListener('pointerout',e=>{const b=e.target.closest('button');if(b&&!b.contains(e.relatedTarget))hideTip()});
stage.addEventListener('mousedown',e=>{
  if(!full&&e.button===0&&e.target.closest('.playerhead')&&!e.target.closest('button'))post('drag');
});
stage.addEventListener('click',e=>{
  hideTip();wake();const b=e.target.closest('[data-do]');
  if(!b){if(vidMenu&&e.target===stage)tracks(vidMenu);return}
  if(b.dataset.do==='control')playerAction(b,b.dataset.id);else post(b.dataset.do);
});
stage.addEventListener('dblclick',e=>{if(e.target===stage)post('full')});
document.addEventListener('keydown',e=>{if(pstate)playerKeys(e)});
for(const [i,dir] of ['w','e','n','nw','ne','s','sw','se'].entries()){
  const el=document.createElement('div');el.className=dir;
  el.onmousedown=e=>{e.preventDefault();post('edge','','',i+10)};$('#edges').append(el);
}
window.chrome.webview.addEventListener('message',({data:{type,data}})=>{
  if(type==='library'){
    state=data;index();
    document.body.classList.toggle('quiet',state.options.motion==='off');
    document.body.classList.toggle('contrast',state.options.contrast==='on');
  }else if(type==='opening')showOpening(data);
  else if(type==='error'||type==='notice')toast(data);
  else playerEvent(type,data);
});
post('ready');
