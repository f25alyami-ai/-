// تحسين واجهة فقط؛ الإرسال يبقى عبر نموذج Razor المحمي ورمز منع تزوير الطلبات.
(() => {
  const log = document.getElementById('inquiryMessages');
  const form = document.querySelector('.inquiry-composer');
  if (!log || !form) return;
  log.scrollTop = log.scrollHeight;
  const input = form.querySelector('textarea');
  const resize = () => { input.style.height = 'auto'; input.style.height = Math.min(input.scrollHeight, 120) + 'px'; };
  input.addEventListener('input', resize);
  resize();
  input.addEventListener('keydown', event => {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing && !form.querySelector('button').disabled) {
      event.preventDefault();
      form.requestSubmit();
    }
  });
  form.addEventListener('submit', () => { form.querySelector('button').disabled = true; });
  window.addEventListener('pageshow', () => { form.querySelector('button').disabled = false; });
})();
