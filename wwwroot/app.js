const $ = id => document.getElementById(id);
const roles = {client:'Клиент',manager:'Менеджер',admin:'Администратор'};
const statuses = {reserved:'Забронировано',out:'Выдано',returned:'Возвращено',cancelled:'Отменено'};
let state;
const money = x => x.toLocaleString('ru-RU')+' ₽';
const date = x => x.split('-').reverse().join('.');
function message(text){ $('msg').textContent=text; }
async function api(path, body){
  const res=await fetch('/api/'+path,body===undefined?{}:{
    method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)
  });
  const result=await res.json().catch(()=>null);
  if(!res.ok){
    if(res.status===401) {
      $('workspace').hidden=$('exit').hidden=true;
      $('login').hidden=false;
      $('who').textContent='';
    }
    throw Error(typeof result==='string'?result:res.status===401?'Войдите в систему или проверьте пароль.':'Операция недоступна.');
  }
  return result;
}
async function refresh(){
  state=await api('state');
  $('login').hidden=true;
  $('workspace').hidden=$('exit').hidden=false;
  $('who').textContent=roles[state.role]+' · '+state.name;
  $('add').hidden=state.role!=='admin';
  for(const key of ['start','end']){
    $(key).min=state.today;
    if(!$(key).value) $(key).value=state.today;
  }
  render();
}
function tab(history){
  $('shop').hidden=history;
  $('history').hidden=!history;
  $('orders').classList.toggle('active',history);
  $('catalog').classList.toggle('active',!history);
}
async function save(path,data,text){
  try{
    await api(path,data);
    await refresh();
    if(path==='rentals') tab(true);
    message(text);
    return true;
  }catch(e){message(e.message);return false;}
}
$('login').onsubmit=async e=>{
  e.preventDefault();
  if(await save('login',Object.fromEntries(new FormData(e.target)),'')) e.target.reset();
};
$('exit').onclick=async()=>{try{await api('logout',{});location.reload();}catch(e){message(e.message);}};
$('add').onsubmit=async e=>{
  e.preventDefault();
  const data=Object.fromEntries(new FormData(e.target));
  data.rate=Number(data.rate);
  if(await save('gear',data,'Предмет добавлен.')) e.target.reset();
};
$('catalog').onclick=()=>{tab(false);message('');refresh().catch(e=>message(e.message));};
$('orders').onclick=()=>{tab(true);message('');refresh().catch(e=>message(e.message));};
function append(parent,tag,text){
  const el=document.createElement(tag);
  el.textContent=text;
  parent.append(el);
  return el;
}
function action(parent,label,path,data,success){
  const btn=append(parent,'button',label);
  btn.onclick=async()=>{
    if(!confirm(label+'?')) return;
    btn.disabled=true;
    await save(path,data,success);
    btn.disabled=false;
  };
}
function render(){
  const start=$('start').value,end=$('end').value;
  const days=(Date.parse(end)-Date.parse(start))/86400000+1;
  const cards=$('cards'),list=$('list');
  cards.replaceChildren();list.replaceChildren();
  const client=state.role==='client';
  for(const g of state.gear){
    if(!(g.category+' '+g.name).toLowerCase().includes($('search').value.toLowerCase().trim())) continue;
    const card=append(cards,'article','');
    append(card,'span',g.category+' · № '+g.id);
    append(card,'h2',g.name);
    append(card,'p',money(g.rate)+' / сутки');
    const busy=state.busy.some(b=>b.gearId===g.id && ((b.start<=end && start<=b.end)||(b.status==='out' && b.end<state.today)));
    if(!(days>=1 && days<=30 && start>=state.today)) append(card,'p','Выберите 1–30 дней с сегодняшнего дня.');
    else if(busy) append(card,'p','Занято на выбранные даты');
    else{
      append(card,'p','Свободно · '+days+' дн. · '+money(days*g.rate));
      if(client) action(card,'Забронировать','rentals',{gearId:g.id,start,end},'Бронь создана. Оплата при выдаче.');
    }
  }
  if(!cards.children.length) cards.textContent='Предметов не найдено.';
  const sum=state.rentals.reduce((s,r)=>s+(r.paidAt?r.total:0),0);
  $('summary').textContent=(client?'Оплачено за всё время · ':'Выручка за всё время · ')+money(sum);
  if(!state.rentals.length) list.textContent='Заказов пока нет.';
  for(const r of state.rentals){
    const row=append(list,'article','');
    const g=state.gear.find(x=>x.id===r.gearId);
    append(row,'span','Заказ № '+r.id+' · '+r.customer+' · '+statuses[r.status]);
    append(row,'h3',g.category+' '+g.name+' · инв. № '+g.id);
    append(row,'p',date(r.start)+' — '+date(r.end)+' · '+money(r.total)+(r.paidAt?' · оплачено '+new Date(r.paidAt).toLocaleDateString('ru-RU'):''));
    const path='rentals/'+r.id+'/';
    if(r.status==='reserved'){
      if(!client && r.start<=state.today && state.today<=r.end) action(row,'Принять оплату и выдать',path+'issue',{},'Выдача оформлена.');
      action(row,'Отменить бронь',path+'cancel',{},'Бронь отменена.');
    }
    if(!client && r.status==='out') action(row,'Принять возврат',path+'return',{},'Возврат оформлен.');
  }
}
$('start').onchange=()=>{if($('end').value<$('start').value) $('end').value=$('start').value;render();};
$('end').onchange=$('search').oninput=render;
tab(false);
refresh().catch(e=>{if(e.message!=='Войдите в систему или проверьте пароль.') message(e.message);});
