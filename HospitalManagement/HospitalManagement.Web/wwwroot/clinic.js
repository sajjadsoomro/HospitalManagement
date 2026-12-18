const noteFields={history:'History and symptoms',findings:'Examination and vitals',assessment:'Assessment and diagnoses',plan:'Care plan and follow-up'};
const visitTime=value=>value.slice(0,16).replace('T',' · ');
const dirtyNote=()=>document.querySelector('#clinical-note')?.dataset.dirty==='yes';
window.addEventListener('beforeunload',event=>{
 if(dirtyNote()){event.preventDefault();event.returnValue=true;}
});

function renderClinic(){
 root.innerHTML=`<aside><div class="brand"><i></i>Hospital<br>Management</div>
 <nav><button class="selected" data-list="today">${icon('appointments')}My visits</button>
 <button data-list="past">${icon('patients')}Past visits</button></nav>
 <div class="profile"><b>${escapeHtml(data.doctorName)}</b><br>${escapeHtml(data.department)}<button id="logout">Sign out</button></div></aside>
 <article class="clinic"><div role="alert"></div><div id="chart"></div></article>`;
 visitList('today');
}
function visitList(section){
 const past=section==='past';
 for(const item of root.querySelectorAll('[data-list]'))item.classList.toggle('selected',item.dataset.list===section);
 const visits=data.appointments.filter(v=>(v.appointmentDateTime.slice(0,10)<day(new Date()))===past);
 if(!past)visits.sort(compareDashboardVisits);
 $('#chart').innerHTML=`<header><div><p>${escapeHtml(data.department)} · ${escapeHtml(data.doctorName)}</p>
 <h1>${past?'Past visits':'My visits today'}</h1></div><button id="refresh">Refresh ↻</button></header>
 <section class="panel"><header><h2>${visits.length} visits</h2><input id="find-visit" type="search" placeholder="Patient name or record number" aria-label="Find a visit"></header>
 <div class="scroll"><table><thead><tr><th>${past?'Date':'Token'}</th><th>Time</th><th>Patient</th><th>Reason</th><th>Status</th><th></th></tr></thead><tbody>
 ${visits.map(v=>{
 const p=data.patients.find(p=>p.id===v.patientId);
 const action=[7,3].includes(v.status)?'Open chart':[2,6,9].includes(v.status)?'Start visit':'';
 return `<tr><td>${past?v.appointmentDateTime.slice(0,10):ticket(v.queueNumber)}</td><td>${v.appointmentDateTime.slice(11,16)}</td>
 <td><b>${escapeHtml(patientName(p))}</b><p>${escapeHtml(p.medicalRecordNumber)}</p></td>
 <td>${escapeHtml(v.reason||'—')}</td><td>${badge(status(v.status),v.final)}</td>
 <td>${action?`<button class="advance" data-visit="${v.id}">${action}</button>`:'Awaiting check-in'}</td></tr>`;
 }).join('')}</tbody></table></div><p class="empty" ${visits.length?'hidden':''}>No matching visits.</p></section>`;
 $('#find-visit').oninput=e=>{
  let matches=0;
  for(const row of root.querySelectorAll('tbody tr')){
   row.hidden=!row.cells[2].textContent.toLowerCase().includes(e.target.value.trim().toLowerCase());
   if(!row.hidden)matches++;
  }
  $('.empty').hidden=matches>0;
 };
}

function noteHistory(note,visit){
 const stamp=new Date(note.recordedUtc+'Z').toLocaleString('en-GB');
 return `<details><summary>${visitTime(visit)}<p>${note.signed?'Signed':'Draft'} · ${escapeHtml(note.author)} · v${note.revision}</p></summary>
 <p>Recorded ${stamp}</p>
 ${note.amendmentReason?`<p>Amendment · ${escapeHtml(note.amendmentReason)}</p>`:''}
 ${Object.entries(noteFields).map(([field,label])=>`<b>${label}</b><p>${escapeHtml(note[field]||'—')}</p>`).join('')}</details>`;
}

async function openChart(id){
 const target=$('#chart');
 const c=await request('/api/clinic/'+id);
 if(!target.isConnected)return;
 const latest=c.notes.find(n=>n.appointmentId===id);
 const signed=latest?.signed;
 target.innerHTML=`<header><div><p>Patient chart · ${visitTime(c.visitTime)}</p><h1>${escapeHtml(c.patient)}</h1>
 <p>${escapeHtml(c.recordNumber)} · DOB ${c.birthDate.slice(0,10)}</p></div>${badge(status(c.status),c.status===3)}</header>
 <div class="chart-grid"><form class="panel" id="clinical-note" autocomplete="off">
 <header><h2>Consultation note</h2>${badge(signed?'Signed':latest?'Draft saved':'New note',!signed)}</header>
 <p>Reason for visit · ${escapeHtml(c.reason||'Not recorded')}</p>
 <fieldset ${signed?'disabled':''}>${Object.entries(noteFields).map(([key,label])=>`<label>${label}<textarea name="${key}" rows="4" maxlength="4000" spellcheck="false">${escapeHtml(latest?.[key])}</textarea></label>`).join('')}</fieldset>
 <label hidden>Reason for amendment<input name="amendmentReason" maxlength="500"></label>
 <div role="alert"></div><footer>${signed?'<button type="button" id="amend">Amend note</button>':'<button value="draft">Save draft</button>'}
 <button class="primary" value="sign" ${signed?'hidden':''}>${signed?'Sign amendment':'Sign note'}</button>
 ${signed&&c.status===7&&c.visitTime.startsWith(day(new Date()))?'<button type="button" class="primary" data-finish="'+id+'">Complete visit</button>':''}</footer></form>
 <section class="panel chart-history"><h2>Patient history</h2><h3>Recorded background</h3>
 <p>${escapeHtml(c.background||'No background recorded.')}</p><h3>Clinical timeline</h3>
 ${c.notes.map(n=>noteHistory(n,c.visitDates[n.appointmentId])).join('')||'<p>No previous notes.</p>'}</section></div>`;
 const form=$('#clinical-note');
 form.oninput=()=>form.dataset.dirty='yes';
 if(signed)$('#amend').onclick=()=>{
  form.querySelector('fieldset').disabled=false;
  form.elements.amendmentReason.closest('label').hidden=false;
  form.elements.amendmentReason.required=true;
  form.querySelector('[value=sign]').hidden=false;
  form.querySelector('[data-finish]')?.remove();
  $('#amend').remove();
 };
 form.onsubmit=async e=>{
  e.preventDefault();
  const sign=e.submitter?.value==='sign';
  if(sign&&!await confirmAction('Sign clinical note?',c.patient+' · '+c.recordNumber+'\nSigned notes can only be changed by adding an amendment.','Sign note'))return;
  const input={...Object.fromEntries(new FormData(form)),patientId:c.patientId,revision:latest?.revision||0,sign};
  const controls=form.querySelectorAll('button,textarea,input');
  controls.forEach(b=>b.disabled=true);
  try{
   await request('/api/clinic/'+id,input);
   form.dataset.dirty='no';
   showFeedback(sign?'Clinical note signed':'Draft saved');
   if(form.isConnected)await openChart(id);
  }catch(error){
   if(form.isConnected)form.querySelector('[role=alert]').textContent=error.message;
  }finally{controls.forEach(b=>b.disabled=false);}
 };
}

async function clinicClick(button){
 if(button.closest('#clinical-note')&&!button.dataset.finish)return;
 if(dirtyNote()&&!await confirmAction('Discard unsaved changes?','Save a draft to keep your changes.','Discard',true))return;
 button.disabled=true;
 try{
  if(button.id==='logout')return await signOut();
  if(button.dataset.visit){
   const id=Number(button.dataset.visit),visit=data.appointments.find(v=>v.id===id);
   if([2,6,9].includes(visit.status)){
    await request('/api/clinic/'+id+'/start',{});
    visit.status=7;
   }
   await openChart(id);
  }else if(button.dataset.finish){
   await request('/api/clinic/'+button.dataset.finish+'/finish',{});
   await refresh();
  }else if(button.dataset.list||button.id==='refresh'){
   const section=button.dataset.list||$('nav .selected').dataset.list;
   await refresh();
   if(section==='past')visitList(section);
  }
 }catch(error){report(error);}
 finally{button.disabled=false;}
}
