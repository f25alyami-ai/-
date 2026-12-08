# اختبار السياسة الحالية: المدير وحده يستطيع فتح وإرسال نماذج إضافة التقييم ورصد الدرجات.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
from verify_login import client, get, post, token
from urllib.error import HTTPError

def denied(action):
    try:
        url, _ = action()
        assert 'AccessDenied' in url or '/Login' in url, url
    except HTTPError as error:
        assert error.code in (403,404)

for i, role in enumerate(['student','instructor','advisor','admin'],1):
    c=client(); _,body=get(c,'/Login')
    _,body=post(c,'/Login',{'Identifier':f'2026000{i}','Password':'Demo@2026!','__RequestVerificationToken':token(body)})
    for path in ['/Courses/1/Assessments/New','/Assessments/1/Grades']:
        if role=='admin':
            _,form=get(c,path)
            assert '<form' in form
            # Invalid input exercises the authorized POST without changing records.
            _,result=post(c,path,{'__RequestVerificationToken':token(form),'Type':'invalid','Scores[1]':'-1'})
            assert '<form' in result
        else:
            denied(lambda:get(c,path))
            denied(lambda:post(c,path,{'__RequestVerificationToken':token(body),'Title':'unauthorized','Scores[1]':'10'}))
    if role in ('student','instructor','admin'):
        _,course=get(c,'/Courses/1')
        assert ('/Assessments/New' in course)==(role=='admin')
        assert ('/Assessments/1/Grades' in course)==(role=='admin')
    print(role,'GET/POST authorization passed')
