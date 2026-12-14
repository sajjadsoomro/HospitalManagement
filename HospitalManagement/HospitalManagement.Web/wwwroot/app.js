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
 dashboard:'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
 patients:'M15 8a4 4 0 1 1-8 0 4 4 0 0 1 8 0M3 21v-2q0-5 8-5t8 5v2',
 doctors:'M4 3v6a6 6 0 0 0 12 0V3M10 15v2a5 5 0 0 0 10 0v-4M3 3h3m8 0h3m5 8a2 2 0 1 1-4 0 2 2 0 0 1 4 0',
 appointments:'M3 5h18v16H3z M7 3v4m10-4v4M3 10h18m-14 5h3m4 0h3',
 accounts:'M12 2l9 4v6q0 6-9 10-9-4-9-10V6z M8 12l3 3 5-6'
};
const icon = k => `<svg viewBox="0 0 24 24"><path d="${icons[k]}"/></svg>`;
function clearSession(){
 clearTimeout(timer);
 dialog.close(); editor.replaceChildren(); root.replaceChildren();
 filters={section:'Today',number:1}; data=null; root.hidden=true; $('#login').hidden=false; page='dashboard';
 $('#credentials').reset(); $('#credentials input[type=password],.secret input').type='password';
}
async function request(path,body){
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
 if(data){clearTimeout(timer); timer=setTimeout(signOut,900000);}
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
 const columns={
  patients:['Patient','Record number','Date of birth','Phone','Doctor'],
  doctors:['Doctor','Department','Specialization','Schedule','Availability'],
  appointments:['Date & time','Patient','Doctor','Reason','Status'],
  accounts:['Username','Role','Linked doctor','Access']
 };
 const rows=records.map(r=>{
  let cells;
  if(k==='patients') cells=[patientName(r),r.medicalRecordNumber,r.dateOfBirth.slice(0,10),r.phoneNumber,doctor(r.doctorId)];
  if(k==='doctors') cells=[r.doctorName,r.department,r.specialization,r.schedule,availability(r,new Date())];
  if(k==='appointments'){
   const p=data.patients?.find(p=>p.id===r.patientId);
   cells=[r.appointmentDateTime.slice(0,16).replace('T',' · '),p?patientName(p):'—',doctor(r.doctorId),r.reason,badge(status(r.status),[3,4,8].includes(r.status))];
  }
  if(k==='accounts') cells=[r.username,data.roles[r.role-1],doctor(r.doctorId),badge(!r.isActive?'Inactive':r.locked?'Locked':'Active',!r.isActive||r.locked)];
  const actions=[];
  if(k==='patients')actions.push(`<button data-history="${r.id}">History</button>`);
  if(k==='appointments'){
   if(data.patients)actions.push(`<button data-changes="${r.id}">Changes</button>`);
   if(allowed(k)&&(r.review||(r.final&&can('AdministerUsers')&&r.appointmentDateTime.slice(0,10)<=day(new Date()))))
    actions.push(`<button data-outcome="${r.id}">${r.final?'Correct':'Review'}</button>`);
  }
  if(k==='patients'||(allowed(k)&&(k!=='appointments'||!r.review&&[1,5,9].includes(r.status))))
   actions.push(`<button data-edit="${r.id}">${!allowed(k)?'View':k==='appointments'?'Reschedule':'Edit'}</button>`);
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
function summary(today){
 const week=Array.from({length:7},(_,offset)=>{
  const date=new Date();
  date.setDate(date.getDate()+offset);
  const count=data.appointments.filter(a=>a.appointmentDateTime.startsWith(day(date))&&![4,8].includes(a.status)).length;
  return {count,label:date.toLocaleDateString('en-GB',{weekday:'short'})};
 });
 const max=Math.max(1,...week.map(d=>d.count));
 const groups=Object.entries(flows);
 return `<div class="summary"><section class="panel"><header><h2>Visits over the next 7 days</h2>
 <button id="refresh">Refresh ↻</button></header><div class="chart">${week.map(d=>
  `<div><b>${d.count}</b><svg viewBox="0 0 30 88" aria-hidden="true"><rect width="30" height="88" rx="5" fill="#eaf4f5"/>
  <rect width="30" height="${88*d.count/max}" y="${88-88*d.count/max}" rx="5" fill="#118d81"/></svg>${d.label}</div>`).join('')}</div></section>
 <section class="panel"><header><h2>Today’s patient flow</h2></header>
 ${groups.map(([label,ids])=>`<button class="flow" data-flow="${label}">${label}<b>${today.filter(a=>ids.includes(a.status)).length}</b></button>`).join('')}</section></div>`;
}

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
 ${data.patients?`<label>Patient<select name="patient"><option value="">All patients</option>${options(data.patients.map(p=>[p.id,patientName(p)+' · '+p.medicalRecordNumber]),f.patient)}</select></label>`:''}
 ${data.doctors?`<label>Doctor<select name="doctor"><option value="">All doctors</option>${options(data.doctors.map(d=>[d.id,d.doctorName]),f.doctor)}</select></label>`:''}
 <label>Status<select name="state"><option value="">All statuses</option>${options(statuses,f.state)}</select></label>
 <button data-section="All" id="reset">Reset</button></div><div id="visits"></div></section>`;
}
function showVisits(){
 const f=filters;
 const records=data.appointments.filter(a=>{
  const date=a.appointmentDateTime.slice(0,10);
  return inSection(a,f.section)&&(!f.from||date>=f.from)&&(!f.to||date<=f.to)
   &&(!f.patient||f.patient===a.patientId)&&(!f.doctor||f.doctor===a.doctorId)
   &&(!f.state||(f.state==='waiting'?flows.Waiting.includes(a.status):+f.state===a.status));
 });
 if(['History','All'].includes(f.section))records.reverse();
 const pages=Math.max(1,Math.ceil(records.length/25));
 f.number=Math.min(pages,Math.max(1,f.number));
 $('#visits').innerHTML=list('appointments',records.slice((f.number-1)*25,f.number*25))+`<header><p>${records.length} ${records.length===1?'visit':'visits'} · Page ${f.number} of ${pages}</p>
 <div><button data-step="-1" ${f.number===1?'disabled':''}>Previous</button><button data-step="1" ${f.number===pages?'disabled':''}>Next</button></div></header>`;
}
async function showChanges(id){
 const changes=await request('/api/appointments/'+id+'/changes');
 const time=value=>value.slice(0,16).replace('T',' ');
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

function render(){
 const home=page==='dashboard', k=home?'appointments':page;
 const tabs=Object.keys(kinds).filter(key=>data[key]);
 const today=data.appointments.filter(a=>a.appointmentDateTime.startsWith(day(new Date())));
 const now=new Date();
 const available=data.doctors?.filter(d=>onDuty(d,now)).length;
 const stats=[['appointments','Today’s appointments',today.length],['patients','Registered patients',data.patients?.length],['doctors','Available doctors',available],['accounts','Active accounts',data.accounts?.filter(a=>a.isActive).length]];
 root.innerHTML=`<aside><div class="brand"><i></i>Hospital<br>Management</div><nav>${['dashboard',...tabs].map(t=>`<button class="${t===page?'selected':''}" data-tab="${t}">${icon(t)}${title(t)}</button>`).join('')}</nav>
 <div class="profile"><b>${escapeHtml(data.username)}</b><br>${escapeHtml(data.role)}<button id="logout">Sign out</button></div></aside>
 <article><header><div><p>${new Date().toLocaleDateString('en-GB',{weekday:'long',day:'numeric',month:'long',year:'numeric'})}</p><h1>${title(page)}</h1></div>
 ${allowed(k)?`<button class="primary" data-edit="0">＋ New ${kinds[k]}</button>`:''}</header><div role="alert"></div>
 ${home?`<section class="cards">${stats.filter(s=>tabs.includes(s[0])).map(([key,label,count])=>`<button data-tab="${key}">${icon(key)}<strong>${count}</strong>${label}</button>`).join('')}</section>`:''}
 ${home?`<div class="sections shortcuts">${['Upcoming','Needs Review'].map(s=>`<button data-section="${s}">${s} · ${data.appointments.filter(a=>inSection(a,s)).length} →</button>`).join('')}</div>`+summary(today):''}
 ${page==='appointments'?appointmentPanel():`
 <section class="panel"><header><h2>${home?'Today’s schedule':title(k)+' ('+data[k].length+')'}</h2>
 ${home?'<button data-section="All">All appointments →</button>':`<input type="search" aria-label="Search ${k}" placeholder="Search ${k}">`}</header>
 ${list(k,home?today:data[k])}</section>`}</article>`;
 if(page==='appointments'){
  showVisits();
  $('#filters').onchange=({target})=>{
   filters[target.name]=['doctor','patient'].includes(target.name)?Number(target.value):target.value;
   filters.number=1;
   if(target.name==='patient')render();else showVisits();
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
  return select('patientId','Patient',data.patients.map(p=>[p.id,patientName(p)+' · '+p.medicalRecordNumber]))+
   select('doctorId','Doctor',doctors)+input('appointmentDateTime','Date & time','datetime-local','required')+
   (r.id?'':select('status','Status',[1,5,9].map(n=>[n,status(n)]))+input('reasonForVisit','Reason for visit'));
 }
 if(k==='accounts') return input('username','Username','text','required autocomplete="off"')+
  input('password',r.id?'New password (optional)':'Password (12+ characters)','password','autocomplete="new-password" minlength="12" '+(r.id?'':'required'))+
  select('role','Role',data.roles.map((role,i)=>[i+1,role]))+select('doctorId','Linked doctor',doctors,true);
 if(k==='outcome')return select('status','Confirmed outcome',[3,4,8].filter(n=>n!==r.status).map(n=>[n,status(n)]))+
  input('note','Reason for change','text','required maxlength="500"');
 return select('status','New status',r.next.map(n=>[n,status(n)]));
}
function openEditor(k,r){
 const view=k==='patients'&&!allowed(k);
 const selectedPatient=data.patients?.find(p=>p.id===r.patientId);
 const heading=k==='outcome'?(r.final?'Correct recorded outcome':'Review past visit'):k==='status'?'Update appointment status':(view?'View ':r.id?'Edit ':'New ')+kinds[k];
 editor.innerHTML=`<h2>${heading}</h2>${k==='outcome'||k==='status'?`<p>${selectedPatient?escapeHtml(patientName(selectedPatient))+' · ':''}${escapeHtml(r.appointmentDateTime.slice(0,16).replace('T',' '))} · ${escapeHtml(doctor(r.doctorId))} · ${status(r.status)}</p>`:''}<fieldset ${view?'disabled':''}>${fields(k,r)}</fieldset>
 ${k==='patients'&&r.id?`<details><summary>Appointment history</summary>${data.appointments.filter(a=>a.patientId===r.id).reverse().map(a=>`<p class="change">${a.appointmentDateTime.slice(0,16).replace('T',' ')} · ${escapeHtml(doctor(a.doctorId))} · ${status(a.status)}<br>${escapeHtml(a.reason)}</p>`).join('')||'<p>No recorded visits.</p>'}</details>`:''}
 <div role="alert"></div><footer><button type="button" id="cancel">${view?'Close':'Cancel'}</button>
 ${view?'':'<button class="primary">Save changes</button>'}</footer>`;
 $('#cancel').onclick=()=>dialog.close();
 if(k==='appointments'){
  editor.elements.patientId.disabled=!!r.id;
  const date=editor.elements.appointmentDateTime;
  const select=editor.elements.doctorId;
  const hint=document.createElement('p');
  hint.setAttribute('aria-live','polite');
  select.after(hint);
  function checkTime(){
   const when=new Date(date.value);
   for(const option of select.options){
    const d=data.doctors.find(d=>d.id===Number(option.value));
    if(!d)continue;
    option.disabled=!!date.value&&!onDuty(d,when);
    option.textContent=d.doctorName+(option.disabled?' (off duty)':'');
   }
   const doctor=data.doctors.find(d=>d.id===Number(select.value));
   hint.textContent=doctor?doctor.schedule:'';
   select.setCustomValidity(doctor&&date.value&&!onDuty(doctor,when)?'Choose another doctor or a time within working hours.':'');
  }
  date.oninput=select.onchange=checkTime;
  checkTime();
 }
 editor.onsubmit=async e=>{
  e.preventDefault();
  const payload={id:r.id||0};
  for(const el of editor.elements){
   if(!el.name)continue;
   payload[el.name]=el.type==='checkbox'?el.checked:el.tagName==='SELECT'&&el.name!=='department'?
    (el.value===''?null:Number(el.value)):el.value;
  }
  if(k==='appointments'&&r.id) payload.status=r.status;
  if(k==='outcome'||k==='status')payload.expected=r.status;
  e.submitter.disabled=true;
  try{await request('/api/'+k,payload); dialog.close(); await refresh();}
  catch(error){report(error);}
  finally{e.submitter.disabled=false;}
 };
 dialog.showModal();
}
root.onclick=async event=>{
 const button=event.target.closest('button');
 if(!button)return;
 const {tab,edit,status,active,unlock}=button.dataset;
 const k=page==='dashboard'?'appointments':page;
 try{
  if(button.id==='logout')return await signOut();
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
  if(tab){page=tab; render();return;}
  if(edit){
   const r=k==='patients'&&+edit?await request('/api/patients/'+edit):{...data[k].find(row=>row.id===+edit)};
   openEditor(k,r);
  }
  if(status)openEditor('status',data.appointments.find(a=>a.id===+status));
  if(active||unlock){
   const account=data.accounts.find(a=>a.id===Number(active||unlock));
   if(!confirm(button.textContent+' '+account.username+'?'))return;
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
  if(!data)return;
  for(const a of data.appointments)a.review=inSection(a,'Needs Review');
  if(['dashboard','appointments'].includes(page))render();
 }
},30000);
refresh().catch(report);
