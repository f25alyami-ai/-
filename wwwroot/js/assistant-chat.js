// يرسل سؤال الطالب إلى معالج Chat ويضيف الفقاعات دون تحديث الصفحة.
// يحفظ سياقًا قصيرًا في ذاكرة الصفحة فقط؛ التحديث أو تغيير المقرر يمسحه.
// يعرض النص باستخدام textContent لتجنب تفسير رد النموذج كـ HTML، ويحافظ على السؤال عند فشل الطلب.
(() => {
  const form=document.getElementById('assistantChat');if(!form)return;
  const log=document.getElementById('chatLog'), input=form.querySelector('[name=Question]'), send=form.querySelector('[type=submit]'), status=document.getElementById('chatStatus');
  const history=[];
  const modeSelect=form.querySelector('[name=mode]');
  const consentLabel=form.querySelector('.chat-consent');
  // العرض فقط يتغير هنا؛ الخادم يعيد فحص الموافقة والصلاحيات ولا يعتمد على إخفاء هذا الخيار.
  function updateMode(){consentLabel.hidden=modeSelect.value!=='groq';}
  modeSelect.addEventListener('change',updateMode);updateMode();
  // نبني عناصر نصية آمنة للفقاعة؛ لا ندخل رد الذكاء الاصطناعي مباشرة في HTML.
  function bubble(text,role,label){
    const item=document.createElement('article');item.className='conversation-message '+role;
    const name=document.createElement('strong');name.textContent=label;item.append(name);
    const body=document.createElement('div');
    // Render only text and a small safe subset of bold Markdown; never HTML.
    text.split(/\n/).forEach(line=>{const p=document.createElement('p');line.split(/(\*\*[^*]+\*\*)/g).forEach(part=>{if(part.startsWith('**')&&part.endsWith('**')){const b=document.createElement('b');b.textContent=part.slice(2,-2);p.append(b);}else p.append(document.createTextNode(part));});body.append(p);});
    item.append(body);log.append(item);item.scrollIntoView({block:'nearest',behavior:matchMedia('(prefers-reduced-motion: reduce)').matches?'auto':'smooth'});
  }
  document.querySelectorAll('[data-question]').forEach(b=>b.addEventListener('click',()=>{input.value=b.dataset.question;input.focus();}));
  document.getElementById('clearChat').addEventListener('click',()=>{history.length=0;log.replaceChildren();status.textContent='بدأت محادثة جديدة.';});
  // منع الإرسال التقليدي يسمح بعرض الرد في المحادثة مع الإبقاء على الصفحة الحالية.
  form.addEventListener('submit',async event=>{
    event.preventDefault();if(!form.reportValidity())return;
    const mode=form.querySelector('[name=mode]').value, consent=form.querySelector('[name=consent]');
    if(mode==='groq'&&!consent.checked){status.textContent='وافق على إرسال السؤال وسياق المحادثة والبيانات التجريبية إلى Groq أولًا.';consent.focus();return;}
    const question=input.value.trim();if(!question)return;
    // FormData ينقل حقول النموذج ورمز الحماية؛ نرفق جزءًا قصيرًا فقط من سياق المحادثة.
    const data=new FormData(form);data.set('history',history.slice(-4).join('\n').slice(-500));
    bubble(question,'student','أنت');send.disabled=true;input.disabled=true;document.getElementById('clearChat').disabled=true;status.textContent='جارٍ إعداد الرد…';log.setAttribute('aria-busy','true');
    try{const response=await fetch(form.action,{method:'POST',body:data});if(!response.ok||!response.headers.get('content-type')?.includes('application/json'))throw Error();
      const result=await response.json();bubble(result.answer,'assistant',result.source);history.push('الطالب: '+question,'المساعد: '+result.answer);while(history.length>4)history.shift();input.value='';status.textContent='تم الرد. يمكنك طرح سؤال متابعة.';
    }catch{status.textContent='تعذر إرسال الرسالة. تحقق من الاتصال أو أعد تسجيل الدخول ثم حاول مجددًا. سؤالك لم يُحذف.';}
    finally{send.disabled=false;input.disabled=false;document.getElementById('clearChat').disabled=false;log.setAttribute('aria-busy','false');input.focus();}
  });
})();
