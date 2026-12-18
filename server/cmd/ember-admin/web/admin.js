const $=q=>document.querySelector(q),all=q=>[...document.querySelectorAll(q)];
const nav={
 home:['运营概览','运营','M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z'],
 users:['用户管理','运营','M2 21v-2a6 6 0 0 1 6-6h2a6 6 0 0 1 6 6v2 M9 3a4 4 0 1 1 0 8a4 4 0 1 1 0-8 M16 4a4 4 0 0 1 0 7 M18 14q4 1 4 7'],
 orders:['充值订单','运营','M5 3h14v18l-3-2-4 2-4-2-3 2z M9 8h6 M9 12h5'],
 ai:['AI 设置','服务设置','M12 3l2.5 7.5L22 13l-7.5 2.5L12 23l-2.5-7.5L2 13l7.5-2.5z M4 2v5M1.5 4.5h5M20 2v5M17.5 4.5h5'],
 payment:['支付设置','服务设置','M3 6h18v14H3z M3 11h18 M7 16h3 M5 6V4h14v2'],
 usage:['调用记录','记录','M3 4v16h18 M7 16v-5M12 16V5M17 16V8'],
 ledger:['余额流水','记录','M5 4h15v16H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2 M3 8h17 M14 12h6v4h-6z'],
 log:['操作日志','记录','M3 10a9 9 0 1 1 2 8 M3 4v6h6 M12 7v5l4 2']
};
const esc=x=>String(x??'').replace(/[&<>"']/g,k=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[k]));
const tiers={free:'按量计费',standard:'旧版普通会员',premium:'旧版高级会员'},date=v=>v?new Date(v*1000).toLocaleString('sv-SE',{timeZone:'Asia/Shanghai'}).slice(0,16):'—';
const nano=v=>{
 const n=Math.abs(v),dec=String(n%1000000000).padStart(9,'0').replace(/0+$/,'').padEnd(2,'0');
 return (v<0?'−':'')+'¥'+Math.floor(n/1000000000)+'.'+dec;
};
const tokenInfo=x=>x.InputTokens==null?'—':'输入 '+x.InputTokens+'　输出 '+x.OutputTokens+'<small>其中缓存命中 '+x.CachedTokens+'</small>';
const modelLabel=k=>k==='premium'?'进阶模型':'标准模型';
const rateText=r=>'输入 '+r.Input/1000+'　缓存 '+r.Cache/1000+'　输出 '+r.Output/1000;
const yuan=x=>'¥'+(x/100).toFixed(2);
const pill=(s,c='')=>'<span class="pill '+c+'">'+esc(s)+'</span>';
const tier=t=>pill(tiers[t]||'未知',t==='premium'?'gold':t==='standard'?'green':'');
const image=id=>'<img src="mark.png" alt="">';
const button=(text,action,style='')=>'<button type="button" class="'+style+'" data-act="'+action+'">'+text+'</button>';
const check=(id,name,on)=>'<label class="check"><input type="checkbox" name="'+id+'" '+(on?'checked':'')+'>'+name+'</label>';
const field=(name,label,value='',opts='')=>'<label>'+label+'<input name="'+name+'" value="'+esc(value)+'" '+opts+'></label>';
const password=(name,label)=>field(name,label,'','type="password" required minlength="10" maxlength="72" autocomplete="new-password"');
const options=(values,current)=>Object.entries(values).map(([id,label])=>'<option value="'+id+'" '+(id===current?'selected':'')+'>'+esc(label)+'</option>').join('');
const dialog=$('#modal'),main=$('#content');
let page='home',query={},version=0,items=[],flash,loaded=false;
function toast(text){
 const el=$('#toast');el.hidden=false;el.textContent=text;clearTimeout(flash);flash=setTimeout(()=>el.hidden=true,3800);
}
function signOut(){
 loaded=false;version++;dialog.close();$('#signin').hidden=false;$('#app').hidden=true;main.innerHTML='';$('#login').elements.password.value='';$('#login').elements.password.focus();
}
async function api(path,body,method=body?'POST':'GET'){
 const res=await fetch(new URL('../api/admin/'+path,import.meta.url),{method,headers:{'X-Ember':'admin','Content-Type':'application/json'},body:body?JSON.stringify(body):undefined,cache:'no-store'});
 const data=await res.json().catch(()=>({}));
 if(!res.ok){if(res.status===401&&path!=='login')signOut();throw Error(data.error||'请求未完成，请稍后重试')}
 return data;
}
function init(){
 $('#nav').innerHTML=Object.entries(nav).map(([id,[title,group,d]],i)=>((i===3||i===5)?'<span class="group">'+group+'</span>':'')+'<a href="#'+id+'"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="'+d+'"/></svg>'+title+'</a>').join('');
}
async function auth(){
 try{
  const who=await api('session');if(!who.SignedIn){signOut();return}
  $('#operator').textContent=who.Name;loaded=true;$('#signin').hidden=true;$('#app').hidden=false;await go();
 }catch{signOut()}
}
$('#login').onsubmit=async e=>{
 e.preventDefault();const f=e.target,btn=f.querySelector('button'),error=f.querySelector('.error');
 error.textContent='';btn.disabled=true;
 try{await api('login',{Name:f.elements.name.value,Password:f.elements.password.value});f.reset();await auth()}catch(e){error.textContent=e.message}
 finally{btn.disabled=false}
};
function overview(s){
 const cards=[['玩家人数',s.Users,'可用余额合计 '+nano(s.BalanceNano)],['今日调用',s.Requests,'失败 '+s.Failed+' 次'],['今日 Token 消费',nano(s.SpentNano),s.Tokens.toLocaleString('zh-CN')+' Token'],['今日充值',yuan(s.Gross),'已支付 '+s.Paid+' 笔']];
 return '<div class="banner"><h2>焰镜运营台</h2><p>平台 AI '+(s.AI?'已启用':'未开启')+'　 /　'+(s.Pay?'收款已开启':'收款已关闭')+'</p>'+button('管理用户','to-users')+'</div>'+
 '<div class="metrics">'+cards.map(([label,n,sub])=>'<div><span>'+label+'</span><strong>'+n+'</strong><small>'+sub+'</small></div>').join('')+'</div>'+
 '<div class="twocol"><div class="panel"><div class="title-row"><h2>每百万 Token 单价（元）</h2>'+button('AI 设置 ›','to-ai','link')+'</div>'+
 ['Standard','Premium'].map((k,i)=>'<div class="row"><div class="details">'+image(i?'tier':'compass')+'<div><b>'+modelLabel(k.toLowerCase())+'</b><code>'+esc(s[k+'Model'])+'</code></div></div><small>'+rateText(s[k+'Rate'])+'</small></div>').join('')+'</div>'+
 '<div class="panel"><div class="title-row"><h2>服务状态</h2>'+button('支付设置 ›','to-payment','link')+'</div>'+
 '<div class="row"><div class="details">'+image('compass')+'<div><b>平台 AI</b><small>角色快照分析与问答</small></div></div>'+pill(s.AI?'已启用':'已关闭',s.AI?'green':'')+'</div>'+
 '<div class="row"><div class="details">'+image('coin')+'<div><b>易支付</b><small>支付宝与微信支付</small></div></div>'+pill(s.Pay?'收款中':'未开启',s.Pay?'green':'')+'</div></div></div>';
}
const headers={users:['用户','余额','使用方式','最近登录','账号状态','操作'],orders:['订单编号 / 用户','用途','订单金额','渠道','状态','下单时间','支付流水号'],usage:['时间','用户','模型','Token 用量','扣费','耗时','结果'],ledger:['时间 / 用户','类型','明细','金额变动','变动后余额','关联编号'],log:['时间','操作人','操作','详情']};
function list(d){
 items=d.Items;
 const users=page==='users',orders=page==='orders';
 const filter=users?'<select name="tier" aria-label="账号类型">'+options({'':'全部用户',funded:'余额大于零',...tiers,blocked:'已停用'},query.tier)+'</select>':orders?'<select name="status" aria-label="状态">'+options({'':'全部订单',paid:'已支付',pending:'待支付'},query.status)+'</select>':'';
 const table=items.map((x,i)=>{
 let row=[];
 if(users)row=[esc(x.Name)+'<small>#'+x.ID+'　注册于 '+date(x.Created)+'</small>',nano(x.BalanceNano),x.Tier==='free'?pill(modelLabel(x.Choice),'green'):tier(x.Tier)+'<small>至 '+date(x.Until)+'</small>',date(x.LastLogin),x.Blocked?pill('已停用','red'):pill('正常','green'),button('管理','user-'+i)];
 if(orders)row=['<code>'+esc(x.ID)+'</code><small>'+esc(x.Name)+'</small>',x.Tier==='topup'?'余额充值':tiers[x.Tier]+' '+x.Days+' 天',yuan(x.Amount),x.Method==='alipay'?'支付宝':'微信',x.Paid?pill('已支付','green')+'<small>'+date(x.Paid)+'</small>':pill('待支付','gold'),date(x.Created),esc(x.Reference||'—')];
 if(page==='usage')row=[date(x.Created),esc(x.Name), '<code>'+esc(x.Model)+'</code>',tokenInfo(x),x.FeeNano==null?'—':nano(x.FeeNano),(x.Elapsed/1000).toFixed(2)+' 秒',x.Status===200?pill('成功','green'):x.Status===0?pill('未完成'):pill('失败 '+x.Status,'red')];
 if(page==='ledger')row=[date(x.Created)+'<small>'+esc(x.Name)+'</small>',pill({usage:'AI 消费',gift:'赠送余额',recharge:'充值'}[x.Kind],x.Kind==='usage'?'':'green'),x.Kind==='usage'?'<b>'+esc(x.Model)+'</b><br>'+tokenInfo(x)+'<small>每百万单价　'+rateText({Input:x.InputRate,Cache:x.CacheRate,Output:x.OutputRate})+'</small>':x.Kind==='gift'?esc(x.Note):x.Note==='alipay'?'支付宝':'微信支付','<b class="'+(x.DeltaNano>0?'credit':'')+'">'+(x.DeltaNano>0?'+':'')+nano(x.DeltaNano)+'</b>',nano(x.BalanceNano),'<code>'+esc(x.Ref)+'</code>'];
 if(page==='log')row=[date(x.Created),esc(x.Name),esc(x.Action),esc(x.Detail)||'—'];
 return '<tr>'+row.map((v,k)=>'<td data-label="'+headers[page][k]+'">'+v+'</td>').join('')+'</tr>';
 }).join('');
 const n=Number(query.page||1),pages=Math.max(1,Math.ceil(d.Total/20));
 return '<div class="bar"><form class="pair" id="search"><input aria-label="搜索" name="q" type="search" maxlength="60" placeholder="'+(orders?'账号、订单号或流水号':'搜索账号或编号')+'" value="'+esc(query.q)+'">'+filter+'<button>查询</button>'+button('重置','reset','link')+'</form>'+(users?button('＋ 新建用户','create','primary'):'<small>北京时间</small>')+'</div>'+
 '<div class="table"><table><thead><tr>'+headers[page].map(v=>'<th>'+v+'</th>').join('')+'</tr></thead><tbody>'+(table||'<tr><td class="empty" colspan="'+headers[page].length+'">'+(users?'暂无匹配用户，可创建账号或等待客户端注册。':'暂无匹配记录')+'</td></tr>')+
 '</tbody></table></div><div class="pages"><span>共 '+d.Total+' 条</span><div class="pair"><button data-act="prev" '+(n===1?'disabled':'')+'>上一页</button>'+n+' / '+pages+'<button data-act="next" '+(n>=pages?'disabled':'')+'>下一页</button></div></div>';
}
function keyFields(d){
 return '<div class="fields">'+field('Key',page==='ai'?'API 密钥':'商户密钥','','autocomplete="new-password" type="password" maxlength="4096" placeholder="'+(d.HasKey?'已加密保存，留空保留原值':'尚未配置')+'"')+
 '<div><small>密钥不会回显，变更服务地址或商户号需重填。</small>'+(d.HasKey?check('ClearKey','清除已保存的密钥',false):'')+'</div></div>';
}
const priceFields=(k,a)=>'<div class="rate-grid">'+[['Input','输入'],['Cache','缓存命中'],['Output','输出']].map(([n,label])=>field(k+n,label,a[k+'Rate'][n]/1000,'required min="0.001" max="10000" type="number" step="0.001" inputmode="decimal"')).join('')+'</div>';
function rates(form,k){
 const r={};
 for(const n of ['Input','Cache','Output']){
  const raw=form.elements[k+n].value;
  if(!/^\d{1,5}(\.\d{1,3})?$/.test(raw)||Number(raw)<0.001||Number(raw)>10000)throw Error('每百万单价须在 0.001 至 10000 元之间，最多三位小数。');
  r[n]=Math.round(Number(raw)*1000);
 }
 if(r.Cache>r.Input)throw Error('缓存命中单价不能超过输入单价。');
 return r;
}
function previewFee(form){
 for(const k of ['Standard','Premium']){
  const box=form.querySelector('#example-'+k);
  try{
   const r=rates(form,k);
   box.textContent='示例费用 '+nano(800*r.Input+200*r.Cache+100*r.Output);
  }catch(e){box.textContent=e.message}
 }
}
function aiForm(d){
 const a=d.Value;
 return '<div class="panel"><div class="top"><div><h2>平台模型接口</h2><p class="help">由后台统一发起请求，客户端不接触平台密钥。</p></div>'+check('Enabled','启用 AI',a.Enabled)+'</div>'+
 '<div class="fields">'+field('Endpoint','服务地址',a.Endpoint,'required type="url"')+'<label>接口协议<select name="Protocol">'+options({responses:'Responses',chat:'Chat Completions'},a.Protocol)+'</select></label></div>'+keyFields(d)+'</div>'+
 '<div class="twocol">'+['Standard','Premium'].map((k,i)=>'<div class="panel"><div class="tierhead">'+image(i?'tier':'compass')+'<h2>'+modelLabel(k.toLowerCase())+'</h2>'+button('测试连接','probe-'+k.toLowerCase())+'</div><div class="stack">'+field(k+'Model','模型 ID',a[k+'Model'],'required maxlength="128" spellcheck="false"')+
 '<div class="tariff"><b>每百万 Token 售价（元）</b>'+priceFields(k,a)+'<strong id="example-'+k+'"></strong><small>输入 1,000，含缓存 200，输出 100</small></div>'+
 '<details><summary>旧版会员限制</summary>'+field(k+'Limit','每日成功调用上限',a[k+'Limit'],'type="number" min="0" max="100000" required')+'<small>仅旧会员有效期内适用，填 0 不限次数。</small></details></div><p class="test-result" id="res-'+k.toLowerCase()+'"></p></div>').join('')+'</div><p class="sub">调价后，已发起的请求按原价结算。玩家需要重新确认自动分析。测试连接使用已保存的配置，会产生上游费用。</p>';
}
function paymentForm(d){
 const p=d.Value;
 return '<div class="panel"><div class="top"><div><h2>易支付收银台</h2><p class="help">暂停后停止新订单，已创建订单仍会核验回调。</p></div>'+check('Enabled','开启收款',p.Enabled)+'</div>'+
 '<div class="fields">'+field('Gateway','易支付网关',p.Gateway,'type="url" placeholder="https://pay.example.com"')+field('Merchant','商户号 PID',p.Merchant,'inputmode="numeric" maxlength="24"')+'</div>'+keyFields(d)+
 '<div class="row"><div class="pair">'+check('Alipay','支付宝',p.Alipay)+check('Wxpay','微信支付',p.Wxpay)+'</div></div></div>'+
 '<div class="panel"><div class="tierhead">'+image('coin')+'<h2>1 元起充</h2></div><p>1 元到账 1 元。单笔最多 10,000 元，支持两位小数。收到支付平台签名通知后入账。</p><p class="help">玩家按实际 Token 消费。'+button('查看模型单价','to-ai','link')+'</p></div>'+
 '<div class="notice">'+(d.Public?'请在商户侧核对该通知地址。':'当前仅本机可用。开通收款前，需要配置公网 HTTPS 回调地址。')+'<code>'+esc(d.Callback)+'</code></div>';
}
function setting(d){
 return '<form class="stack" id="settings" data-revision="'+d.Revision+'">'+(page==='ai'?aiForm(d):paymentForm(d))+
 '<div class="actions form-actions"><span class="error" role="alert"></span>'+button('放弃更改','refresh')+'<button type="submit" class="primary">保存设置</button></div></form>';
}
function modal(title,html,submit,confirm='确认'){
 dialog.innerHTML='<form class="stack"><h2>'+esc(title)+'</h2>'+html+'<div class="error" role="alert"></div><div class="actions">'+button('取消','cancel')+'<button class="primary" type="submit">'+confirm+'</button></div></form>';
 dialog.querySelector('form').onsubmit=async e=>{
  e.preventDefault();const f=e.target,b=f.querySelector('[type=submit]');b.disabled=true;
  try{await submit(Object.fromEntries(new FormData(f)));dialog.close()}catch(e){f.querySelector('.error').textContent=e.message}finally{b.disabled=false}
 };
 dialog.showModal();
}
function userActions(x){
 const requestID=crypto.randomUUID().replaceAll('-','');
 modal('管理 '+x.Name,'<div class="pair">'+tier(x.Tier)+(x.Blocked?pill('已停用','red'):pill('正常','green'))+'</div><small>当前余额 '+nano(x.BalanceNano)+(x.Until?'　旧会员至 '+date(x.Until):'')+'</small>'+
 '<label>操作<select name="Action">'+options({gift:'赠送余额',[x.Blocked?'unblock':'block']:x.Blocked?'恢复账号':'停用账号',...(x.Until?{revoke:'撤销旧版会员时间'}:{}),logout:'撤销所有登录',reset:'重置密码'},'gift')+'</select></label><div id="extra" class="stack"></div>',
 async v=>{
  if(v.Action==='gift'){v.Amount=amount(v.Amount);v.RequestID=requestID}
  await api('users/'+x.ID,{...v,Revision:x.Revision},'PATCH');toast('账号已更新');await render()
 },'确认操作');
 const show=()=>{
  const op=dialog.querySelector('select').value;
  $('#extra').innerHTML=op==='gift'?field('Amount','赠送金额（元）','','inputmode="decimal" placeholder="0.00" required')+field('Note','用途（玩家可见）','','maxlength="60" placeholder="例如，内测体验" required')+'<small>赠送会直接增加可用余额，单独记账，不计入实收。</small>':op==='reset'?password('Password','新密码')+'<p class="help">修改后该账号需要重新登录。</p>':'<p class="notice">'+({revoke:'将立即清空两档会员的剩余时间，此操作不会发起退款。',block:'该账号将被强制退出，并停止使用平台 AI。',unblock:'允许此账号重新登录。',logout:'该用户需要在所有客户端重新登录。'}[op])+'</p>';
 };
 dialog.querySelector('select').onchange=show;show();
}
function amount(v){
 if(v.trim()==='')return 0;
 if(!/^\d{1,5}(\.\d{1,2})?$/.test(v)||Number(v)<=0||Number(v)>10000)throw Error('请输入大于零且不超过一万元的金额，最多两位小数。');
 return Math.round(Number(v)*100);
}
async function save(e){
 e.preventDefault();const form=e.target,submit=form.querySelector('[type=submit]'),err=form.querySelector('.error');err.textContent='';
 const val=Object.fromEntries(new FormData(form));const clear=!!val.ClearKey;delete val.ClearKey;
 const kind=page;
 for(const el of form.querySelectorAll('input[type=checkbox]'))if(el.name!=='ClearKey')val[el.name]=el.checked;
 try{
  if(kind==='ai')for(const k of ['Standard','Premium']){
    val[k+'Limit']=Number(val[k+'Limit']);val[k+'Rate']=rates(form,k);
    for(const n of ['Input','Cache','Output'])delete val[k+n];
   }
  const change=async()=>{
   await api(kind,{Revision:Number(form.dataset.revision),Value:val,ClearKey:clear},'PUT');toast('设置已保存');await render()
  };
  if(kind==='payment'&&val.Enabled||clear)modal('确认变更','<p>'+(clear?'清除密钥后需重新填写才能恢复服务。':'将接收 1 元起的真实充值订单，请确认商户和回调地址已正确配置。')+'</p>',change,'确认保存');
  else{submit.disabled=true;await change()}
 }catch(ex){err.textContent=ex.message}finally{submit.disabled=false}
}
async function render(){
 const tick=++version;if(!loaded)return;
 const listing=Object.hasOwn(headers,page);
 const path=page==='home'?'summary':listing?page+'?'+new URLSearchParams(query):page;
 try{
  const result=await api(path);
  if(tick!==version)return;
  main.innerHTML=page==='home'?overview(result):listing?list(result):setting(result);
  if(listing){
   $('#search').onsubmit=e=>{e.preventDefault();query=Object.fromEntries(new FormData(e.target));render()};
   if($('#search select'))$('#search select').onchange=()=>$('#search').requestSubmit()
  }else if(page!=='home'){
    const form=$('#settings');form.onsubmit=save;
    if(page==='ai'){form.oninput=()=>previewFee(form);previewFee(form)}
   }
 }catch(err){if(tick===version)main.innerHTML='<p class="notice">'+esc(err.message)+'</p>'}
}
async function go(){
 query={};page=location.hash.slice(1);if(!Object.hasOwn(nav,page))page='home';
 document.title=nav[page][0]+' · 焰镜';$('#title').textContent=nav[page][0];$('#category').textContent='焰镜  /  '+nav[page][1];
 for(const a of all('nav a'))a.classList.toggle('active',a.hash==='#'+page);
 dialog.close();main.innerHTML='<p class="sub">正在读取…</p>';await render()
}
window.onhashchange=go;
document.addEventListener('click',async e=>{
 const el=e.target.closest('[data-act]');if(!el)return;const act=el.dataset.act;
 try{
  if(act==='cancel')dialog.close();
  if(act==='logout'){await api('logout',{});signOut()}
  if(act==='refresh')await render();
  if(act==='reset'){query={};await render()}
  if(act==='prev'||act==='next'){query.page=String(Math.max(1,Number(query.page||1)+(act==='next'?1:-1)));await render()}
  if(act.startsWith('to-'))location.hash=act.slice(3);
  if(act.startsWith('user-'))userActions(items[Number(act.slice(5))]);
  if(act==='create')modal('创建用户',field('Name','用户账号','','required minlength="3" maxlength="60" autocomplete="off"')+password('Password','初始密码')+'<small>密码至少 10 位。创建后可在用户管理中赠送余额。</small>',async values=>{
   await api('users',values);query={};toast('用户已创建');await render()
  },'创建用户');
  if(act==='password')modal('修改管理员密码',field('Old','原密码','','type="password" autocomplete="current-password" required')+password('New','新密码')+'<small>所有后台登录将失效，首次登录凭据文件会自动移除。</small>',async values=>{
   await api('password',values);signOut();toast('请使用新密码登录')
  });
  if(act.startsWith('probe-')){
   const t=act.slice(6),res=$('#res-'+t);el.disabled=true;res.textContent='正在请求已保存的模型…';
   try{const d=await api('ai/test',{Tier:t});res.textContent=d.Model+' · '+(d.Elapsed/1000).toFixed(1)+' 秒　'+d.Answer}
   catch(ex){res.textContent=ex.message}finally{el.disabled=false}
  }
 }catch(ex){toast(ex.message)}
});
init();auth();
