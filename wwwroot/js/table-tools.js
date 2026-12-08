// تحسين تدريجي للجداول: بحث وفلاتر من الصفوف المحملة أصلًا، دون طلب بيانات إضافية.
// يجمع البحث والفلاتر معًا ويحدث عدد النتائج ورسالة عدم وجود تطابق.
// يضيف أسماء الأعمدة للخلايا حتى يمكن عرض كل صف كبطاقة على الهاتف؛ لا يغيّر السجلات.
// Progressive enhancement: tables remain usable when JavaScript is unavailable.
document.querySelectorAll('.table-wrap table').forEach((table,index)=>{
  const rows=[...table.querySelectorAll('tbody tr')]; if(!rows.length)return;
  const headers=[...table.querySelectorAll('thead th')].map(h=>h.textContent.trim());
  table.classList.add('responsive-cards');
  // أسماء الأعمدة تصبح تسميات داخل بطاقات الهاتف كي لا يضيع معنى كل قيمة عند إخفاء رأس الجدول.
  rows.forEach(row=>[...row.cells].forEach((cell,i)=>cell.dataset.label=headers[i]||'الإجراء'));
  const toolbar=document.createElement('div');toolbar.className='table-tools';
  const search=document.createElement('input'); search.type='search';search.placeholder='ابحث في السجلات…';search.setAttribute('aria-label','البحث في '+(table.closest('section')?.querySelector('h1')?.textContent||'الجدول'));toolbar.append(search);
  const filters=[];
  // نستخرج قيم التصفية من الصفوف الموجودة؛ لا نحتاج طلبًا إضافيًا إلى قاعدة البيانات.
  for(const title of ['المقرر','حالة']){
    const column=headers.findIndex(h=>h.includes(title));if(column<0)continue;
    const value=row=>{const cell=row.cells[column];return (cell.querySelector('select')?.selectedOptions[0]?.textContent||cell.textContent).trim();};
    const select=document.createElement('select');select.setAttribute('aria-label','تصفية حسب '+headers[column]);
    select.add(new Option('الكل — '+headers[column],''));[...new Set(rows.map(value))].sort().forEach(v=>select.add(new Option(v,v)));
    filters.push({select,value}); toolbar.append(select);
  }
  const count=document.createElement('span');count.setAttribute('role','status');toolbar.append(count);
  const empty=document.createElement('p');empty.className='table-empty';empty.textContent='لا توجد نتائج مطابقة. جرّب تغيير البحث أو الفلاتر.';empty.hidden=true;
  table.closest('.table-wrap').before(toolbar);table.closest('.table-wrap').after(empty);
  function apply(){let visible=0;const query=search.value.trim().toLocaleLowerCase();rows.forEach(row=>{row.hidden=!(row.textContent.toLocaleLowerCase().includes(query)&&filters.every(f=>!f.select.value||f.value(row)===f.select.value));if(!row.hidden)visible++;});count.textContent=`${visible} من ${rows.length} سجل`;empty.hidden=visible!==0;}
  search.addEventListener('input',apply);filters.forEach(f=>f.select.addEventListener('change',apply));apply();
});
