const $ = selector => document.querySelector(selector);
const root = $('#workspace'), dialog = $('dialog'), editor = $('#editor');
const escapeHtml = value => String(value ?? '').replace(/[&<>"']/g, c => '&#'+c.charCodeAt(0)+';');
const title = s => s[0].toUpperCase()+s.slice(1).replace(/[A-Z]/g, ' $&');
const can = key => data.permissions.includes(key);
const day = d => [d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-');
const patientName = p => p.firstName+' '+p.lastName;
const doctor = id => data.doctors?.find(d=>d.id===id)?.doctorName || '—';
const status = id => title(data.statuses[id-1]);
let data, timer, page='dashboard';
const kinds = {patients:'patient',doctors:'doctor',appointments:'appointment',accounts:'account'};
const allowed = k => can(k==='accounts'?'AdministerUsers':'Manage'+title(k));
const icons = {
 settings:'M3 6h18M3 12h18M3 18h18M8 3v6m8 0v6m-9 0v6',
 dashboard:'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
 patients:'M15 8a4 4 0 1 1-8 0 4 4 0 0 1 8 0M3 21v-2q0-5 8-5t8 5v2',
 doctors:'M4 3v6a6 6 0 0 0 12 0V3M10 15v2a5 5 0 0 0 10 0v-4M3 3h3m8 0h3m5 8a2 2 0 1 1-4 0 2 2 0 0 1 4 0',
 appointments:'M3 5h18v16H3z M7 3v4m10-4v4M3 10h18m-14 5h3m4 0h3',
 accounts:'M12 2l9 4v6q0 6-9 10-9-4-9-10V6z M8 12l3 3 5-6'
};
const icon = k => `<svg viewBox="0 0 24 24"><path d="${icons[k]}"/></svg>`;
const confirmation=$('#confirmation'),feedback=$('#feedback');
let feedbackTimer;
function confirmAction(title,detail,label,warning=false){
 $('#confirm-title').textContent=title;
 $('#confirm-detail').textContent=detail;
 $('#confirmation .primary').textContent=label;
 confirmation.classList.toggle('warning',warning);
 confirmation.returnValue='';
 return new Promise(resolve=>{
  confirmation.onclose=()=>{
   $('#confirm-detail').textContent='';
   resolve(confirmation.returnValue==='accept');
  };
  confirmation.showModal();
 });
}
const bookingResult=$('#booking-result');
const printToken=$('#print-token'),slip=$('#token-slip');
printToken.onclick=()=>window.print();
function showBookingResult(saved,patient,doctorId){
 const token=$('#booking-token');
 const visitDetails=doctor(doctorId)+' · '+saved.appointmentDateTime.slice(0,16).replace('T',' ');
 printToken.hidden=saved.queueNumber==null;
 if(saved.queueNumber!=null){
  token.textContent='Token number';
  const number=document.createElement('strong');
  number.textContent=ticket(saved.queueNumber);
  token.append(number);
  slip.querySelector('strong').textContent=number.textContent;
  slip.querySelector('div').textContent=visitDetails;
 }else{
  token.textContent=saved.tokenAtCheckIn?'Token issued at check-in':'Token issued on the appointment day';
 }
 $('#booking-details').textContent=patientName(patient)+'\n'+visitDetails;
 bookingResult.onclose=()=>{
  printToken.hidden=true;
  slip.querySelector('strong').textContent='';
  slip.querySelector('div').textContent='';
  token.replaceChildren();
  $('#booking-details').textContent='';
 };
 bookingResult.showModal();
}
function notifyStatus(next,visit){
 const messages={3:'Consultation completed',4:'Appointment cancelled',6:'Patient checked in',7:'Consultation started',8:'Marked as no-show'};
 showFeedback((messages[next]||'Status updated')+(visit.queueNumber?' · '+ticket(visit.queueNumber):''));
}
function showFeedback(message){
 clearTimeout(feedbackTimer);
 feedback.textContent='✓ '+message;
 feedbackTimer=setTimeout(()=>feedback.textContent='',3500);
}
function clearSession(){
 confirmation.close('back');
 bookingResult.close();
 feedback.textContent='';
 clearTimeout(timer);
 dialog.close(); editor.replaceChildren(); root.replaceChildren();
 directory={}; filters={section:'Today',number:1}; data=null; root.hidden=true; $('#login').hidden=false; page='dashboard';
 $('#credentials').reset(); $('#credentials input[type=password],.secret input').type='password';
}
async function request(path,body,background=false){
 const response=await fetch(path,body===undefined?{}:{
  method:'POST',headers:{'Content-Type':'application/json','X-Hospital':'1'},body:JSON.stringify(body)
 });
 if(response.status===401){
  clearSession();
  throw Error(path==='/login'?'Check your sign-in details or contact your administrator.':'');
 }
 const json=response.headers.get('content-type')?.includes('application/json');
 const result=json?await response.json():null;
 if(!response.ok) throw Error(typeof result==='string'?result:'Unable to complete the request. Check the details or try again.');
 if(data&&!background){clearTimeout(timer); timer=setTimeout(signOut,900000);}
 return result;
}
async function signOut(){
 clearSession();
 try{await request('/logout',{});}catch{$('#login [role=alert]').textContent='Sign-out failed. Close this browser session.';}
}
async function refresh(){
 data=await request('/api/workspace');
 clearTimeout(timer); timer=setTimeout(signOut,900000);
 $('#login').hidden=true; root.hidden=false;
 render();
}
function report(error){
 const target=dialog.open?editor:data?root:$('#login');
 target.querySelector('[role=alert]').textContent=error.message;
}
$('#credentials').onsubmit=async e=>{
 e.preventDefault();
 const form=e.target;
 form.querySelector('button.primary').disabled=true;
 try{
  await request('/login',Object.fromEntries(new FormData(form)));
  form.reset(); form.querySelector('[role=alert]').textContent='';
  await refresh();
 }catch(error){report(error);}
 finally{form.querySelector('button.primary').disabled=false;}
};
$('#reveal').onclick=e=>{
 const input=$('.secret input');
 input.type=input.type==='password'?'text':'password';
 e.currentTarget.ariaLabel=input.type==='password'?'Show password':'Hide password';
};
const badge = (text,muted=false)=>`<span class="badge ${muted?'muted':''}">${escapeHtml(text)}</span>`;
function onDuty(d,when){
 const minute=when.getHours()*60+when.getMinutes();
 return d.isActive&&d.isAvailable&&d.shifts.some(s=>s.day===when.getDay()&&s.start<=minute&&minute<s.end);
}
function availability(d,now){
 const available=onDuty(d,now);
 const label=!d.isActive?'Inactive':!d.isAvailable?'Paused':available?'Available':'Off duty';
 return `<span data-availability="${d.id}">${badge(label,!available)}</span>`;
}
function updateAvailability(){
 if(!data?.doctors)return;
 const now=new Date();
 const total=root.querySelector('.cards [data-tab="doctors"] strong');
 if(total)total.textContent=data.doctors.filter(d=>onDuty(d,now)).length;
 if(page==='doctors'){
  for(const d of data.doctors){
   const cell=root.querySelector(`[data-availability="${d.id}"]`);
   if(cell)cell.outerHTML=availability(d,now);
  }
  root.querySelector('input[type=search]')?.dispatchEvent(new Event('input'));
 }
}
// Refresh only the visible values, without extending the authenticated session.
function scheduleUpdate(){
 setTimeout(()=>{updateAvailability();scheduleUpdate();},60000-Date.now()%60000);
}
scheduleUpdate();
document.addEventListener('visibilitychange',()=>{if(!document.hidden)updateAvailability();});
function list(k,records){
 const compact=k==='appointments'&&page==='dashboard';
 const columns={
  patients:['Patient','Record number','Date of birth','Phone','Doctor'],
  doctors:['Doctor','Department','Specialization','Schedule','Availability'],
  appointments:compact?['Queue','Time','Patient','Doctor','Status']:['Queue','Date & time','Patient','Doctor','Reason','Status'],
  accounts:['Username','Role','Linked doctor','Access']
 };
 const rows=records.map(r=>{
  let cells;
  if(k==='patients') cells=[patientName(r),r.medicalRecordNumber,r.dateOfBirth.slice(0,10),r.phoneNumber,doctor(r.doctorId)];
  if(k==='doctors') cells=[r.doctorName,r.department,r.specialization,r.schedule,availability(r,new Date())];
  if(k==='appointments'){
   const p=data.patients?.find(p=>p.id===r.patientId);
   cells=[ticket(r.queueNumber),r.appointmentDateTime.slice(0,16).replace('T',' · '),p?patientName(p):'—',doctor(r.doctorId),r.reason,badge(status(r.status),[3,4,8].includes(r.status))];
   if(compact){
    cells[1]=r.appointmentDateTime.slice(11,16);
    cells.splice(4,1);
   }
  }
  if(k==='accounts') cells=[r.username,data.roles[r.role-1],doctor(r.doctorId),badge(!r.isActive?'Inactive':r.locked?'Locked':'Active',!r.isActive||r.locked)];
  const actions=[];
  if(k==='patients'&&allowed('appointments'))actions.push(`<button data-book="${r.id}">Book appointment</button>`);
  if(k==='patients')actions.push(`<button data-history="${r.id}">History</button>`);
  if(k==='appointments'&&!compact){
   if(data.patients)actions.push(`<button data-changes="${r.id}">Changes</button>`);
   if(allowed(k)&&(r.review||(r.final&&can('AdministerUsers')&&r.appointmentDateTime.slice(0,10)<=day(new Date()))))
    actions.push(`<button data-outcome="${r.id}">${r.final?'Correct':'Review'}</button>`);
  }
  if(k==='patients'||(!compact&&allowed(k)&&(k!=='appointments'||!r.review&&[1,5].includes(r.status))))
   actions.push(`<button data-edit="${r.id}">${!allowed(k)?'View':k==='appointments'?'Reschedule':'Edit'}</button>`);
  if(k==='appointments'&&allowed(k)&&!r.review){
   const advance=r.next.includes(6)?[6,'Check in']:r.next.includes(7)?[7,'Start']:r.status===7?[3,'Complete']:null;
   if(advance)actions.push(`<button class="advance" data-advance="${advance[0]}" data-id="${r.id}">${advance[1]}</button>`);
  }
  if(k==='appointments'&&allowed(k)&&!r.review&&r.next.length)
   actions.push(`<button data-status="${r.id}">Status</button>`);
  if(k==='accounts'&&r.username!==data.username){
   actions.push(`<button data-active="${r.id}">${r.isActive?'Deactivate':'Activate'}</button>`);
   if(r.locked) actions.push(`<button data-unlock="${r.id}">Unlock</button>`);
  }
  return `<tr>${cells.map((c,i)=>'<td>'+(i===cells.length-1&&k!=='patients'?c:escapeHtml(c))+'</td>').join('')}<td>${actions.join('')}</td></tr>`;
 });
 return `<div class="scroll"><table><thead><tr>${columns[k].map(c=>'<th>'+c+'</th>').join('')}<th></th></tr></thead><tbody>${rows.join('')}</tbody></table></div><p class="empty" ${rows.length?'hidden':''}>No matching ${k}.</p>`;
}
function ticket(n){return n?'#'+String(n).padStart(3,'0'):'—';}
function queueBoard(){
 if(!data.queues?.length)return '';
 return `<section class="panel queues"><h2>Now serving</h2>
 <div>${data.queues.map(q=>`<button data-queue="${q.doctorId}" title="View queue for ${escapeHtml(q.doctorName)}">
 ${escapeHtml(q.doctorName)} <span class="serving ${q.serving==='—'?'idle':''}">${escapeHtml(q.serving)}</span></button>`).join('')}</div>
 </section>`;
}

const syncTime=()=>new Date().toLocaleTimeString('en-GB');
let checkingQueue=false;
async function pollQueue(){
 if(!data||!['dashboard','appointments'].includes(page)||dialog.open||document.hidden||checkingQueue)return;
 const current=data;
 checkingQueue=true;
 try{
  const result=await request('/api/queue',undefined,true);
  if(data!==current||dialog.open||!['dashboard','appointments'].includes(page))return;
  const ids=new Set(result.visits.map(a=>a.id));
  const others=data.appointments.filter(a=>!a.appointmentDateTime.startsWith(result.day)&&!ids.has(a.id));
  const old=data.appointments.filter(a=>a.appointmentDateTime.startsWith(result.day));
  const changed=JSON.stringify(old)!==JSON.stringify(result.visits)||JSON.stringify(data.queues)!==JSON.stringify(result.queues);
  if(changed){
   data.queues=result.queues;
   result.patients?.forEach(rememberPatient);
   data.appointments=[...others,...result.visits].sort((a,b)=>a.appointmentDateTime.localeCompare(b.appointmentDateTime));
   if(page==='appointments')showVisits();
   else render();
  }
  if($('#sync'))$('#sync').textContent='Updated '+syncTime();
 }catch{
  if(data===current&&$('#sync'))$('#sync').textContent='Update failed · showing last known queue';
 }finally{checkingQueue=false;}
}
setInterval(pollQueue,15000);
document.addEventListener('visibilitychange',pollQueue);

const sections=['Today','Upcoming','Needs Review','History','All'];
const flows={'Waiting':[6,9,2],'In progress':[7],'Completed':[3],'Cancelled':[4],'No show':[8]};
let filters={section:'Today',number:1};
function inSection(a,section){
 const date=a.appointmentDateTime.slice(0,10),today=day(new Date());
 switch(section){
  case 'Today':return date===today;
  case 'Upcoming':return date>today&&!a.final;
  case 'Needs Review':return date<today&&!a.final;
  case 'History':return a.final;
  default:return true;
 }
}
function appointmentPanel(){
 const f=filters;
 const options=(rows,selected)=>rows.map(([id,text])=>`<option value="${id}" ${String(id)===String(selected)?'selected':''}>${escapeHtml(text)}</option>`).join('');
 const patient=data.patients?.find(p=>p.id===f.patient);
 const statuses=data.statuses.map((s,i)=>[i+1,title(s)]);
 statuses.push(['waiting','Waiting']);
 return `<section class="panel">
 <header><h2>${patient?'Appointment history · '+escapeHtml(patientName(patient)):'Visit worklist'}</h2>
 <div>${patient&&allowed('appointments')?'<button data-follow="'+patient.id+'">＋ Follow-up</button>':''}<button id="refresh">Refresh ↻</button></div></header>
 <div class="sections">${sections.map(s=>`<button data-section="${s}" aria-pressed="${s===f.section}">${s} (${data.appointments.filter(a=>(!patient||a.patientId===patient.id)&&inSection(a,s)).length})</button>`).join('')}</div>
 ${f.section==='Needs Review'?'<p class="notice">Confirm the actual outcome and document the reason. No attendance has been assumed.</p>':''}
 <div id="filters">
 <label>From<input type="date" name="from" value="${escapeHtml(f.from)}"></label>
 <label>Through<input type="date" name="to" value="${escapeHtml(f.to)}"></label>
 ${data.patients&&!patient?`<label>Patient<input type="search" name="patientText" value="${escapeHtml(f.patientText)}" placeholder="Name, MRN or phone"></label>`:''}
 ${data.doctors?`<label>Doctor<select name="doctor"><option value="">All doctors</option>${options(data.doctors.map(d=>[d.id,d.doctorName]),f.doctor)}</select></label>`:''}
 <label>Status<select name="state"><option value="">All statuses</option>${options(statuses,f.state)}</select></label>
 <button data-section="All" id="reset">Reset</button></div><div id="visits"></div></section>`;
}
function showVisits(){
 const f=filters;
 const term=f.patientText?.trim().toLowerCase();
 const digits=term?.replace(/\D/g,'');
 const ids=term?new Set(data.patients.filter(p=>
  (patientName(p)+' '+p.medicalRecordNumber).toLowerCase().includes(term)||
  (digits&&/^[+\d ()./-]+$/.test(term)&&p.phoneNumber.replace(/\D/g,'').includes(digits))
 ).map(p=>p.id)):null;
 const records=data.appointments.filter(a=>{
  if(ids&&!ids.has(a.patientId))return;
  const date=a.appointmentDateTime.slice(0,10);
  return inSection(a,f.section)&&(!f.from||date>=f.from)&&(!f.to||date<=f.to)
   &&(!f.patient||f.patient===a.patientId)&&(!f.doctor||f.doctor===a.doctorId)
   &&(!f.state||(f.state==='waiting'?flows.Waiting.includes(a.status):+f.state===a.status));
 });
 if(f.section==='Today')records.sort(compareDashboardVisits);
 if(['History','All'].includes(f.section))records.reverse();
 const pages=Math.max(1,Math.ceil(records.length/25));
 f.number=Math.min(pages,Math.max(1,f.number));
 $('#visits').innerHTML=list('appointments',records.slice((f.number-1)*25,f.number*25))+`<header><p>${records.length} ${records.length===1?'visit':'visits'} · Page ${f.number} of ${pages}</p>
 <div><button data-step="-1" ${f.number===1?'disabled':''}>Previous</button><button data-step="1" ${f.number===pages?'disabled':''}>Next</button></div></header>`;
}
async function showChanges(id){
 const changes=await request('/api/appointments/'+id+'/changes');
 const time=value=>value.slice(0,16).replace('T',' ');
 dialog.oncancel=null;
 editor.onsubmit=null;
 editor.innerHTML=`<h2>Appointment changes</h2>${changes.map(c=>`<section class="change">
 <b>${escapeHtml(c.username)} · ${time(c.changedUtc)} UTC</b>
 <p>${c.previousStatus?status(c.previousStatus)+' → ':''}${status(c.status)}</p>
 ${c.previousTime?`<p>Before · ${time(c.previousTime)} · ${escapeHtml(doctor(c.previousDoctorId))} · ${escapeHtml(c.previousReasonForVisit)}</p>`:''}
 <p>Saved · ${time(c.visitTime)} · ${escapeHtml(doctor(c.doctorId))}</p>${escapeHtml(c.note)}</section>`).join('')||'<p class="change">No changes recorded since tracking began.</p>'}
 <footer><button type="button" id="cancel">Close</button></footer>`;
 $('#cancel').onclick=()=>dialog.close();
 dialog.showModal();
}

let directory={};

function rememberPatient(patient){
 const index=data.patients.findIndex(p=>p.id===patient.id);
 if(index<0)data.patients.push(patient);
 else data.patients[index]=patient;
}
function mountSearch(host,state,choose){
 const picking=!!choose;
 let delay,lookupVersion=0;
 host.innerHTML=`<div class="lookup">
  <label>Find a patient<input type="search" maxlength="254" placeholder="Name, phone or medical record number" autocomplete="off"></label>
  <label>Date of birth<input type="date" max="${day(new Date())}"></label>
  <button type="button" class="clear">Clear</button></div>
  <div class="matches" aria-live="polite"></div>`;
 const search=host.querySelector('[type=search]'),birth=host.querySelector('[type=date]');
 const box=host.querySelector('.matches');
 search.value=state.term||'';
 birth.value=state.birthDate||'';
 function run(page,wait=0){
  const version=++lookupVersion;
  clearTimeout(delay);
  Object.assign(state,{term:search.value,birthDate:birth.value||null,page});
  if(picking&&!state.term.trim()&&!state.birthDate){
   box.innerHTML='<p>Search for an existing record before registering a new patient.</p>';
   return;
  }
  box.textContent='Searching…';
  delay=setTimeout(async()=>{
   if(!host.isConnected||version!==lookupVersion||picking&&!dialog.open)return;
   try{
    const {items,total}=await request('/api/patients/search',state);
    if(!host.isConnected||version!==lookupVersion||picking&&!dialog.open)return;
    const pages=Math.max(1,Math.ceil(total/10));
    if(page>pages)return run(pages);
    if(!total){
     box.innerHTML='<p>No matching patients. Check spelling, phone or date of birth.</p>';
     return;
    }
    const names=items.map(p=>patientName(p).toLowerCase());
    box.innerHTML=`<div class="pagination"><span>${total} found · Page ${page} of ${pages}</span>
     <button type="button" class="prev" ${page===1?'disabled':''}>Previous</button>
     <button type="button" class="next" ${page===pages?'disabled':''}>Next</button></div>`+
     (picking?items.map((p,i)=>`<button type="button" class="match" data-index="${i}">
       <span><b>${escapeHtml(patientName(p))}</b>${names.indexOf(names[i])!==names.lastIndexOf(names[i])?' · Same name':''}
       <small>${escapeHtml(p.medicalRecordNumber)}</small></span>
       <span>DOB ${p.dateOfBirth.slice(0,10)}<small>Phone •••• ${escapeHtml(p.phoneNumber.replace(/\D/g,'').slice(-4))}</small></span>
       <strong>Select →</strong></button>`).join(''):list('patients',items));
    box.querySelector('.prev').onclick=()=>run(page-1);
    box.querySelector('.next').onclick=()=>run(page+1);
    box.querySelectorAll('.match').forEach(button=>button.onclick=()=>choose(items[+button.dataset.index]));
    if(!picking)items.forEach(rememberPatient);
   }catch(error){if(host.isConnected&&version===lookupVersion)box.textContent=error.message;}
  },wait);
 }
 search.oninput=birth.oninput=()=>run(1,300);
 host.querySelector('.clear').onclick=()=>{search.value=birth.value='';run(1);search.focus();};
 host.onkeydown=e=>{
  if(e.key==='Enter'&&e.target===search){e.preventDefault();return;}
  if(!['ArrowDown','ArrowUp'].includes(e.key)||e.target===birth)return;
  const buttons=[...box.querySelectorAll(picking?'.match':'[data-book], [data-history]')];
  if(!buttons.length)return;
  e.preventDefault();
  const index=buttons.indexOf(e.target);
  if(e.key==='ArrowUp'&&index<=0)search.focus();
  else buttons[Math.min(buttons.length-1,index+(e.key==='ArrowDown'?1:-1))]?.focus();
 };
 run(state.page||1);
 if(picking)search.focus();
}
function findPatient(draft={},state={}){
 editor.onsubmit=e=>e.preventDefault();
 editor.innerHTML=`<h2>New appointment</h2><p>Identify the patient by name and date of birth.</p>
  <section class="patient-picker"></section><div role="alert"></div>
  <footer><button type="button" id="cancel">Cancel</button>
  ${allowed('patients')?'<button type="button" id="register">＋ Register new patient</button>':''}</footer>`;
 dialog.oncancel=null;
 if(!dialog.open)dialog.showModal();
 dialog.scrollTop=0;
 $('#cancel').onclick=()=>dialog.close();
 const proceed=p=>{
  rememberPatient(p);
  return openEditor('appointments',{...draft,patientId:p.id,doctorId:draft.doctorId||p.doctorId}, {state});
 };
 mountSearch($('.patient-picker'),state,proceed);
 if($('#register'))$('#register').onclick=()=>{
  const seed={dateOfBirth:state.birthDate};
  if(/^\+?[\d ()./-]+$/.test(state.term)&&state.term.replace(/\D/g,'').length>=7&&/[+ ()]/.test(state.term))
   seed.phoneNumber=state.term;
  openEditor('patients',seed,{back:()=>findPatient(draft,state),proceed});
 };
}
document.addEventListener('keydown',e=>{
 if(e.ctrlKey&&e.key.toLowerCase()==='k'){
  const search=(dialog.open?editor:root).querySelector('.lookup [type=search]');
  if(search){e.preventDefault();search.focus();}
 }
});
function identity(p,r){
 const upcoming=data.appointments.find(a=>a.patientId===p.id&&a.id!==r.id&&!a.final&&new Date(a.appointmentDateTime)>new Date());
 return `<section class="identity"><b>${escapeHtml(patientName(p))}</b>
 ${r.id?'':'<button type="button" id="change-patient">Change</button>'}
 <p>DOB ${p.dateOfBirth.slice(0,10)} · ${escapeHtml(p.medicalRecordNumber)} · Phone •••• ${escapeHtml(p.phoneNumber.replace(/\D/g,'').slice(-4))}</p>
 ${upcoming?`<p class="notice">Upcoming appointment · ${upcoming.appointmentDateTime.slice(0,16).replace('T',' ')} · ${escapeHtml(doctor(upcoming.doctorId))}</p>`:''}</section>`;
}

function dashboardPriority(visit){
 return visit.status===7 ? 0 : visit.final ? 2 : 1;
}
function compareDashboardVisits(a,b){
 return dashboardPriority(a)-dashboardPriority(b)
  || (a.queueRank||0)-(b.queueRank||0)
  || (a.queueNumber??Number.MAX_SAFE_INTEGER)-(b.queueNumber??Number.MAX_SAFE_INTEGER)
  || a.appointmentDateTime.localeCompare(b.appointmentDateTime)
  || a.id-b.id;
}
const modes=['Hybrid','Scheduled only','Walk-in only'];
function settingsPage(){
 const s=data.booking;
 const options=(items,value)=>items.map((label,i)=>`<option value="${i}" ${value===i?'selected':''}>${label}</option>`).join('');
 return `<form id="settings" class="panel">
  <h2>Appointments and queues</h2>
  <p>These rules apply to both apps. Existing bookings and issued tickets stay valid.</p>
  <fieldset>
   <label>Hospital appointment mode<select name="mode">${options(modes,s.mode)}</select></label>
   <label>Serving order<select name="order">${options(['Ticket number','First come, first served','Scheduled arrivals first'],s.order)}</select></label>
   <label>Ticket numbering<select name="shared">${options(['Separate per doctor','Hospital-wide'],Number(s.sharedNumbers))}</select></label>
   <label>First ticket each day<input type="number" name="first" min="1" max="999" required value="${s.firstNumber}"></label>
   <label class="check"><input name="advance" type="checkbox" ${s.allowAdvance?'checked':''}> Allow advance bookings</label>
  </fieldset>
  <p>Walk-ins join the waiting list immediately during working hours. First come, first served issues scheduled tickets at check-in. Other orders issue them on the appointment day.</p>
  <p>Numbers reset daily. An existing sequence continues from its highest number. Switching to hospital-wide numbering preserves any duplicate tickets already issued today.</p>
  <h2>Doctor exceptions</h2>
  <fieldset>${data.doctors.map(d=>`<label>${escapeHtml(d.doctorName)} · ${escapeHtml(d.department)}
   <select name="doctor${d.id}">${options(['Use hospital mode',...modes],(s.overrides[d.id]??-1)+1)}</select></label>`).join('')}</fieldset>
  <footer><button type="button" id="refresh">Reload</button><button class="primary">Save settings</button></footer>
 </form>`;
}
async function saveSettings(event){
 event.preventDefault();
 const form=event.currentTarget, values=new FormData(form), overrides={};
 for(const d of data.doctors){
  const n=Number(values.get('doctor'+d.id));
  if(n)overrides[d.id]=n-1;
 }
 const payload={version:data.booking.version,mode:+values.get('mode'),order:+values.get('order'),
  sharedNumbers:values.get('shared')==='1',firstNumber:+values.get('first'),allowAdvance:values.has('advance'),overrides};
 form.querySelector('.primary').disabled=true;
 try{
  await request('/api/settings',payload);
  await refresh();
  showFeedback('Settings saved');
 }catch(error){report(error);}
 finally{form.querySelector('.primary').disabled=false;}
}
function render(){
 if(data.role==='Doctor'){page='clinic';renderClinic();return;}
 const home=page==='dashboard', k=home?'appointments':page;
 const tabs=Object.keys(kinds).filter(key=>data[key]);
 if(can('ManageSettings'))tabs.push('settings');
 const today=data.appointments.filter(a=>a.appointmentDateTime.startsWith(day(new Date())));
 const stats=[['appointments','Today’s appointments',today.length,'Today'],['patients','Waiting now',today.filter(a=>flows.Waiting.includes(a.status)).length,'Waiting'],['doctors','In progress',today.filter(a=>a.status===7).length,'In progress'],['accounts','Completed today',today.filter(a=>a.status===3).length,'Completed']];
 root.innerHTML=`<aside><div class="brand"><i></i>Hospital<br>Management</div><nav>${['dashboard',...tabs].map(t=>`<button class="${t===page?'selected':''}" data-tab="${t}">${icon(t)}${title(t)}</button>`).join('')}</nav>
 <div class="profile"><b>${escapeHtml(data.username)}</b><br>${escapeHtml(data.role)}<button id="logout">Sign out</button></div></aside>
 <article class="${home?'overview':''}"><header><div><p>${new Date().toLocaleDateString('en-GB',{weekday:'long',day:'numeric',month:'long',year:'numeric'})}</p><h1>${title(page)}</h1></div>
 <div class="page-actions">
 ${home?`<div class="sections shortcuts">${['Upcoming','Needs Review'].map(s=>`<button data-section="${s}">${s} · ${data.appointments.filter(a=>inSection(a,s)).length}</button>`).join('')}</div>`:''}
 ${allowed(k)?`<button class="primary" data-edit="0">＋ New ${kinds[k]}</button>`:''}
 </div></header><div role="alert"></div>
 ${home?`<section class="cards">${stats.map(([key,label,count,filter])=>`<button data-flow="${filter}">${icon(key)}<strong>${count}</strong>${label}</button>`).join('')}</section>`:''}
 ${home?queueBoard():''}
 ${page==='settings'?settingsPage():page==='patients'?'<section class="panel directory"></section>':page==='appointments'?appointmentPanel():`
 <section class="panel"><header><h2>${home?'Today’s schedule':title(k)+' ('+data[k].length+')'}</h2>
 ${home?`<div><span id="sync" role="status">Updated ${syncTime()}</span> <button id="refresh">Refresh ↻</button><button data-section="All">All appointments →</button></div>`:`<input type="search" aria-label="Search ${k}" placeholder="Search ${k}">`}</header>
 ${list(k,home?today.sort(compareDashboardVisits):data[k])}</section>`}</article>`;
 if(page==='settings'){$('#settings').onsubmit=saveSettings;return;}
 if(page==='patients'){mountSearch($('.directory'),directory);return;}
 if(page==='appointments'){
  showVisits();
  $('#filters').oninput=({target})=>{
   filters[target.name]=target.name==='doctor'?Number(target.value):target.value;
   filters.number=1;
   showVisits();
  };
  return;
 }
 if(!home) $('input[type=search]').oninput=e=>{
  let count=0;
  for(const row of root.querySelectorAll('tbody tr')){
   row.hidden=!row.textContent.toLowerCase().includes(e.target.value.trim().toLowerCase());
   if(!row.hidden) count++;
  }
  $('.empty').hidden=count>0;
 };
}

function fields(k,r){
 const input=(name,label,type='text',extra='')=>`<label>${label}<input name="${name}" type="${type}" value="${escapeHtml(r[name])}" ${extra}></label>`;
 const check=(name,label)=>`<label class="check"><input type="checkbox" name="${name}" ${r[name]?'checked':''}>${label}</label>`;
 const select=(name,label,options,optional=false)=>`<label>${label}<select name="${name}" ${optional?'':'required'}><option value="">${optional?'Unassigned':'Select…'}</option>${options.map(([id,text])=>`<option value="${escapeHtml(id)}" ${id===r[name]?'selected':''}>${escapeHtml(text)}</option>`).join('')}</select></label>`;
 const doctors=(data.doctors||[]).filter(d=>d.id===r.doctorId||d.isActive&&(k!=='appointments'||d.isAvailable)).map(d=>[d.id,d.doctorName]);
 const contact=input('phoneNumber','Phone','tel','required maxlength="50"')+input('email','Email','email')+input('address','Address');
 if(k==='patients'){
  r.dateOfBirth=r.dateOfBirth?.slice(0,10);
  return input('firstName','First name','text','required')+input('lastName','Last name','text','required')+
   input('dateOfBirth','Date of birth','date','required')+select('gender','Gender',[[0,'Male'],[1,'Female']])+
   contact+select('doctorId','Doctor',doctors,true)+input('emergencyContactName','Emergency contact')+
   input('emergencyContactRelationship','Relationship')+input('emergencyContactPhone','Emergency phone','tel')+
   `<label>Medical history<textarea name="medicalHistory">${escapeHtml(r.medicalHistory)}</textarea></label>`+
   check('consentToTreatment','Treatment consent obtained');
 }
 if(k==='doctors'){
  if(!r.id) r.isActive=r.isAvailable=true;
  return input('doctorName','Doctor name','text','required')+select('department','Department',data.departments.map(d=>[d,d]))+
   input('specialization','Specialization','text','required')+contact+input('schedule','Schedule','text','required placeholder="Mon-Fri 08:00-17:00"')+
   check('isAvailable','Allow bookings during working hours')+check('isActive','Active');
 }
 if(k==='appointments'){
  r.status??=1;
  r.visitDate=r.appointmentDateTime?.slice(0,10)||r.visitDate||day(new Date());
  r.visitTime=r.appointmentDateTime?.slice(11,16)||r.visitTime;
  const departments=[...new Set(data.doctors.map(d=>d.department))].sort();
  return `<label>Department<select id="department"><option value="">All departments</option>${departments.map(d=>`<option>${escapeHtml(d)}</option>`).join('')}</select></label>`+
   select('doctorId','Doctor',doctors)+input('visitDate','Date','date','required')+input('visitTime','Time','time','required')+
   '<div class="slots" aria-live="polite"></div>'+
   (r.id?'':select('status','Visit type',[1,5,9].map(n=>[n,n===9?'Walk-in':status(n)]))+input('reasonForVisit','Reason for visit'));
 }
 if(k==='accounts') return input('username','Username','text','required autocomplete="off"')+
  input('password',r.id?'New password (optional)':'Password (12+ characters)','password','autocomplete="new-password" minlength="12" '+(r.id?'':'required'))+
  select('role','Role',data.roles.map((role,i)=>[i+1,role]))+select('doctorId','Linked doctor',doctors,true);
 if(k==='outcome')return select('status','Confirmed outcome',[3,4,8].filter(n=>n!==r.status).map(n=>[n,status(n)]))+
  input('note','Reason for change','text','required maxlength="500"');
 return select('status','New status',r.next.map(n=>[n,status(n)]));
}
async function openEditor(k,r,flow={}){
 let policy;
 if(k==='appointments'){
  const current=data, wasOpen=dialog.open;
  try{policy=await request('/api/appointments/rules');}
  catch(error){report(error);return;}
  if(data!==current||dialog.open!==wasOpen)return;
 }
 const registration=k==='patients'&&!r.id;
 dialog.oncancel=flow.back?e=>{e.preventDefault();flow.back();}:null;
 const view=k==='patients'&&!allowed(k);
 const selectedPatient=data.patients?.find(p=>p.id===r.patientId);
 if(k==='appointments'&&!selectedPatient)throw Error('Patient unavailable. Refresh and check the record.');
 const heading=k==='outcome'?(r.final?'Correct recorded outcome':'Review past visit'):k==='status'?'Update appointment status':(view?'View ':r.id?'Edit ':'New ')+kinds[k];
 editor.innerHTML=`<h2>${heading}</h2>${k==='appointments'?identity(selectedPatient,r):''}${k==='outcome'||k==='status'?`<p>${selectedPatient?escapeHtml(patientName(selectedPatient))+' · ':''}${escapeHtml(r.appointmentDateTime.slice(0,16).replace('T',' '))} · ${escapeHtml(doctor(r.doctorId))} · ${status(r.status)}</p>`:''}<div class="${k==='patients'?'patient-fields':'editor-fields'}"><fieldset ${view?'disabled':''}>${fields(k,r)}</fieldset>
 ${k==='patients'&&r.id?`<details><summary>Appointment history</summary>${data.appointments.filter(a=>a.patientId===r.id).reverse().map(a=>`<p class="change">${a.appointmentDateTime.slice(0,16).replace('T',' ')} · ${escapeHtml(doctor(a.doctorId))} · ${status(a.status)}<br>${escapeHtml(a.reason)}</p>`).join('')||'<p>No recorded visits.</p>'}</details>`:''}
 </div><div role="alert"></div><footer><button type="button" id="cancel">${view?'Close':'Cancel'}</button>
 ${registration&&!flow.proceed&&allowed('appointments')?'<button id="save-book">Save &amp; Book</button>':''}
 ${view?'':`<button class="primary">${flow.proceed?'Save &amp; Continue':k==='appointments'?'Confirm appointment':'Save changes'}</button>`}</footer>`;
 $('#cancel').onclick=flow.back||(()=>dialog.close());
 if(k==='appointments'){
  if($('#change-patient'))$('#change-patient').onclick=()=>{
   const draft=Object.fromEntries(new FormData(editor));
   delete draft.reasonForVisit;
   findPatient({...draft,status:+draft.status,doctorId:+draft.doctorId},flow.state);
  };
  const date=editor.elements.visitDate,time=editor.elements.visitTime;
  const select=editor.elements.doctorId,department=$('#department'),slots=$('.slots');
  const type=editor.elements.status;
  date.min=day(new Date());
  if(!policy.allowAdvance){date.max=date.min;if(!r.id)date.value=date.min;}
  let forcedWalkIn=false;
  function configureVisit(){
   const mode=policy.modes[select.value]??0;
   if(type){
    for(const option of type.options){
     option.disabled=option.hidden=!option.value||(mode===2?option.value!=='9':mode===1&&option.value==='9');
    }
    if(forcedWalkIn||!type.selectedOptions.length||type.selectedOptions[0].disabled)type.value=mode===2?'9':'1';
    forcedWalkIn=mode===2;
    type.closest('label').hidden=mode===2;
   }
   const walkIn=type?.value==='9';
   for(const field of [date,time]){
    field.disabled=walkIn;
    field.closest('label').hidden=walkIn;
   }
   editor.querySelector('footer .primary').textContent=walkIn?'Issue token':'Confirm appointment';
   return walkIn;
  }
  if(type)type.onchange=updateTimes;
  department.onchange=()=>{
   for(const option of select.options){
    const d=data.doctors.find(d=>d.id===Number(option.value));
    option.hidden=!!(d&&department.value&&d.department!==department.value);
    if(option.hidden&&option.selected)select.value='';
   }
   updateTimes();
  };
  function checkTime(){
   const d=data.doctors.find(d=>d.id===+select.value);
   time.setCustomValidity(d&&date.value&&time.value&&!onDuty(d,new Date(date.value+'T'+time.value))?
    'Choose a time within working hours.':'');
  }
  let revision=0;
  async function updateTimes(){
   const version=++revision;
   if(configureVisit()){
    slots.textContent='Walk-in · Arrival time is recorded automatically. The patient joins the waiting list immediately.';
    return;
   }
   checkTime();
   const d=data.doctors.find(d=>d.id===+select.value);
   slots.textContent='Select a doctor and date for suggested times.';
   if(!d||!date.value)return;
   slots.textContent='Checking schedule…';
   try{
    const times=await request('/api/appointments/times',{doctorId:d.id,day:date.value,excludeId:r.id||null});
    if(!slots.isConnected||version!==revision)return;
    slots.innerHTML=`<p>${escapeHtml(d.schedule)}</p>${times.length?times.map(t=>`<button type="button">${escapeHtml(t)}</button>`).join(''):'No suggested times on this date.'}`;
    slots.querySelectorAll('button').forEach(button=>button.onclick=()=>{
     time.value=button.textContent;
     checkTime();
     time.focus();
    });
   }catch{slots.textContent='Could not load suggestions. Check the schedule before booking.';}
  }
  time.oninput=checkTime;
  date.oninput=select.onchange=updateTimes;
  updateTimes();
 }
 editor.onsubmit=async e=>{
  e.preventDefault();
  const payload={id:r.id||0};
  for(const el of editor.elements){
   if(!el.name)continue;
   payload[el.name]=el.type==='checkbox'?el.checked:el.tagName==='SELECT'&&el.name!=='department'?
    (el.value===''?null:Number(el.value)):el.value;
  }
  if(k==='appointments'){
   const walkIn=payload.status===9;
   if(!walkIn)payload.appointmentDateTime=payload.visitDate+'T'+payload.visitTime;
   payload.patientId=r.patientId;
   if(r.id)payload.status=r.status;
   const action=r.id?'Reschedule appointment':'Book appointment';
   const details=patientName(selectedPatient)+' · DOB '+selectedPatient.dateOfBirth.slice(0,10)+' · '+selectedPatient.medicalRecordNumber+'\n'+doctor(payload.doctorId)+' · '+(walkIn?'Walk-in now':payload.appointmentDateTime.replace('T',' '));
   if(!walkIn&&!await confirmAction(action+'?',details,action))return;
  }
  if(k==='outcome'||k==='status'){
   payload.expected=r.status;
   if([4,8].includes(payload.status)){
    const action=payload.status===4?'Cancel appointment':'Mark as no-show';
    const details=(selectedPatient?patientName(selectedPatient)+' · '+selectedPatient.medicalRecordNumber+'\n':'')+
     doctor(r.doctorId)+' · '+r.appointmentDateTime.slice(0,16).replace('T',' ');
    if(!await confirmAction(action+'?',details,action,true))return;
   }
  }
  if(k==='status'){payload.doctorId=r.doctorId;payload.queueNumber=r.queueNumber;}
  const buttons=[...editor.querySelectorAll('footer button')];
  buttons.forEach(b=>b.disabled=true);
  const cancel=dialog.oncancel;
  dialog.oncancel=e=>e.preventDefault();
  try{
   const saved=await request('/api/'+k,payload);
   if(registration&&(flow.proceed||e.submitter?.id==='save-book')){
    data.patientCount++;
    rememberPatient(saved);
    render();
    if(flow.proceed)await flow.proceed(saved);
    else await openEditor('appointments',{patientId:saved.id,doctorId:saved.doctorId});
    return;
   }
   dialog.close();
   if(k==='appointments')showBookingResult(saved,selectedPatient,payload.doctorId);
   await refresh();
   if(k==='status'||k==='outcome')notifyStatus(payload.status,r);
  }catch(error){report(error);}
  finally{
   buttons.forEach(b=>b.disabled=false);
   if(buttons[0]?.isConnected)dialog.oncancel=cancel;
  }
 };
 if(!dialog.open)dialog.showModal();
 dialog.scrollTop=0;
}
root.onclick=async event=>{
 const button=event.target.closest('button');
 if(!button)return;
 if(page==='clinic')return clinicClick(button);
 const {tab,edit,status,active,unlock}=button.dataset;
 const k=page==='dashboard'?'appointments':page;
 try{
  if(button.dataset.queue){
   filters={section:'Today',number:1,doctor:Number(button.dataset.queue)};
   page='appointments';render();return;
  }
  if(button.dataset.advance){
   const visit=data.appointments.find(a=>a.id===Number(button.dataset.id));
   const patient=data.patients.find(p=>p.id===visit.patientId);
   if(!patient)throw Error('Refresh and verify the patient before continuing.');
   const next=Number(button.dataset.advance);
   if(![6,7,3].includes(next)||!visit.next.includes(next))throw Error('Refresh to check the current status.');
   button.disabled=true;
   try{
    await request('/api/status',{id:visit.id,expected:visit.status,status:next,doctorId:visit.doctorId,queueNumber:visit.queueNumber});
    await refresh();
    notifyStatus(next,visit);
   }finally{button.disabled=false;}
   return;
  }
  if(button.id==='logout')return await signOut();
  if(button.dataset.book)return openEditor('appointments',{patientId:+button.dataset.book});
  if(button.id==='refresh')return await refresh();
  const {section,flow,history,follow,changes,outcome,step}=button.dataset;
  if(step){filters.number+=Number(step);showVisits();return;}
  if(changes)return await showChanges(changes);
  if(outcome)return openEditor('outcome',data.appointments.find(a=>a.id===+outcome));
  if(follow)return openEditor('appointments',{patientId:+follow});
  if(section||flow||history||tab==='appointments'){
   const patient=history?+history:page==='appointments'&&button.id!=='reset'&&!tab?filters.patient:null;
   filters={section:section||(history?'All':'Today'),number:1,patient,
    state:flow==='Waiting'?'waiting':flows[flow]?.[0]};
   page='appointments';render();return;
  }
  if(tab==='settings'&&can('ManageSettings')){page=tab;await refresh();return;}
  if(tab){page=tab;render();if(tab==='dashboard')await pollQueue();return;}
  if(edit){
   if(k==='appointments'&&edit==='0')return findPatient();
   if(k==='patients'&&edit==='0')return openEditor('patients',{dateOfBirth:directory.birthDate});
   const r=k==='patients'&&+edit?await request('/api/patients/'+edit):{...data[k].find(row=>row.id===+edit)};
   openEditor(k,r);
  }
  if(status)openEditor('status',data.appointments.find(a=>a.id===+status));
  if(active||unlock){
   const account=data.accounts.find(a=>a.id===Number(active||unlock));
   if(!await confirmAction(button.textContent+' account?',account.username,button.textContent,account.isActive&&!!active))return;
   await request('/api/accounts/'+account.id+(active?'/active':'/unlock'),{active:!account.isActive});
   await refresh();
  }
 }catch(error){report(error);}
};
window.addEventListener('pageshow',event=>{if(event.persisted)location.reload();});
let calendarDay=day(new Date());
setInterval(()=>{
 const now=day(new Date());
 if(now!==calendarDay){
  calendarDay=now;
  if(!data||page==='clinic')return;
  for(const a of data.appointments)a.review=inSection(a,'Needs Review');
  if(['dashboard','appointments'].includes(page)){render();pollQueue();}
 }
},30000);
refresh().catch(report);
