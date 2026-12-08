// تنقل أقسام لوحة المتابعة باستخدام جزء الرابط بعد # دون إعادة تحميل الصفحة.
// يدير قائمة الهاتف والتركيز بلوحة المفاتيح والخلفية، ثم حركات تفاصيل الطلاب والرسوم.
// هذه وظائف عرض فقط؛ الحماية الفعلية للبيانات تظل في الخادم.
function showSection(id) {
  const aliases = { reports: 'students', management: 'overview' };
  id = aliases[id] || id;
  if (!document.getElementById(id)?.classList.contains('page-section')) id = 'overview';
  document.querySelectorAll('.page-section').forEach(section => section.classList.toggle('hidden', section.id !== id));
  document.querySelectorAll('#sideNav a').forEach(link => link.classList.toggle('active', link.hash === '#' + id));
  const pageName = document.getElementById('pageName');
  if (pageName) pageName.textContent = document.querySelector('#sideNav a[href="#' + id + '"]')?.textContent || 'نظرة عامة';
  closeMenu();
}
const sidebar = document.querySelector('.sidebar'), menuButton = document.querySelector('.mobile-menu');
let backdrop, menuClose;
function closeMenu() {
  if (!sidebar) return;
  const wasOpen = sidebar.classList.contains('open');
  sidebar.classList.remove('open');
  document.body.classList.remove('menu-open');
  if (backdrop) backdrop.hidden = true;
  menuButton?.setAttribute('aria-expanded', 'false');
  document.querySelector('.shell > main')?.removeAttribute('inert');
  sidebar.inert = matchMedia('(max-width:900px)').matches;
  if (wasOpen) menuButton?.focus();
}
if (sidebar && menuButton) {
  sidebar.id = 'navigationDrawer';
  menuButton.setAttribute('aria-controls', sidebar.id);
  menuButton.setAttribute('aria-expanded', 'false');
  menuClose = document.createElement('button');
  menuClose.type = 'button'; menuClose.className = 'menu-close'; menuClose.textContent = 'إغلاق القائمة ×';
  menuClose.addEventListener('click', closeMenu); sidebar.prepend(menuClose);
  backdrop = document.createElement('button'); backdrop.type = 'button'; backdrop.className = 'menu-backdrop'; backdrop.hidden = true;
  backdrop.tabIndex = -1; backdrop.setAttribute('aria-label', 'إغلاق القائمة'); backdrop.addEventListener('click', closeMenu); document.body.append(backdrop);
  menuButton.addEventListener('click', () => {
    sidebar.inert = false; sidebar.classList.add('open'); backdrop.hidden = false;
    document.body.classList.add('menu-open'); menuButton.setAttribute('aria-expanded','true');
    document.querySelector('.shell > main')?.setAttribute('inert',''); menuClose.focus();
  });
  sidebar.addEventListener('keydown', event => {
    if (!sidebar.classList.contains('open')) return;
    if (event.key === 'Escape') {event.preventDefault(); closeMenu();}
    if (event.key === 'Tab') {
      const items = [...sidebar.querySelectorAll('a,button,input,select')].filter(e=>!e.disabled && e.getClientRects().length);
      const first = items[0], last = items.at(-1);
      if (event.shiftKey && document.activeElement === first) {event.preventDefault(); last.focus();}
      else if (!event.shiftKey && document.activeElement === last) {event.preventDefault(); first.focus();}
    }
  });
  sidebar.querySelectorAll('a').forEach(a=>a.addEventListener('click',closeMenu));
  matchMedia('(max-width:900px)').addEventListener('change',closeMenu);
}
window.addEventListener('hashchange', () => showSection(location.hash.slice(1)));
showSection(location.hash.slice(1));

// Keep native summary keyboard behavior and a no-JavaScript fallback.
document.querySelectorAll('.student-performance').forEach(details => {
  const summary = details.querySelector('summary');
  let animation = null;
  let opening = details.open;
  summary.addEventListener('click', event => {
    if (window.matchMedia('(prefers-reduced-motion: reduce)').matches || !details.animate) return;
    event.preventDefault();
    const start = details.getBoundingClientRect().height;
    opening = animation ? !opening : !details.open;
    if (animation) { animation.onfinish = null; animation.cancel(); }
    details.open = true;
    const end = opening ? details.getBoundingClientRect().height : summary.getBoundingClientRect().height + 2;
    animation = details.animate([{ height: `${start}px` }, { height: `${end}px` }], {
      duration: 260, easing: 'cubic-bezier(.2,.65,.3,1)'
    });
    animation.onfinish = () => { details.open = opening; animation = null; };
  });
});

// Animate each chart once, only when it enters the viewport.
if ('IntersectionObserver' in window) {
  const observer = new IntersectionObserver(entries => entries.forEach(entry => {
    if (!entry.isIntersecting) return;
    const fill = entry.target;
    if (!matchMedia('(prefers-reduced-motion: reduce)').matches) fill.animate([{transform:'scaleX(0)'},{transform:'scaleX(1)'}],{duration:600,easing:'ease-out'});
    observer.unobserve(fill);
  }), {threshold:.25});
  document.querySelectorAll('.grade-chart-fill').forEach(fill=>observer.observe(fill));
}
