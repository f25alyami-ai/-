# يفحص الموافقة وتقييد Groq بالحسابات التجريبية فقط؛ لا يختبر اتصالًا خارجيًا ناجحًا.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
from verify_login import client,get,post,token
from urllib.error import HTTPError
import html
def login(i):
 c=client();_,b=get(c,'/Login');post(c,'/Login',{'Identifier':i,'Password':'Demo@2026!','__RequestVerificationToken':token(b)});return c
c=login('20269001');_,b=get(c,'/Assistant?CourseId=1')
assert 'Groq' in b
_,answer=post(c,'/Assistant?handler=Groq',{'CourseId':1,'__RequestVerificationToken':token(b)})
assert 'يلزم الموافقة' in html.unescape(answer)
c=login('20260001');_,b=get(c,'/Assistant?CourseId=1')
try:
 post(c,'/Assistant?handler=Groq',{'CourseId':1,'consent':'true','__RequestVerificationToken':token(b)})
 raise AssertionError('Non-demo request allowed')
except HTTPError as e:assert e.code==403
print('Groq consent and demo-only gates passed; no external requests made')
