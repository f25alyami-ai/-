# اختبار قديم لمسارات المقررات؛ توقعاته لوصول المدير لم تعد مطابقة للسياسة الحالية.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
from verify_login import client, get, post, token
from urllib.error import HTTPError

for role in ['student', 'instructor', 'advisor', 'admin']:
    c = client()
    _, body = get(c, '/Login')
    post(c, '/Login', {'Identifier': role+'@example.test', 'Password':'Demo@2026!', '__RequestVerificationToken':token(body)})
    for section in [1,2,3,999]:
        allowed = role in ['student','instructor'] and section != 999
        try:
            _, body = get(c, '/Courses/'+str(section))
            assert allowed
            assert '/#courses' in body and '<table>' in body
        except HTTPError as error:
            assert not allowed and error.code == 404
    print(role, 'course access verified')
