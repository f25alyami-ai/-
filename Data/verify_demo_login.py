# يتحقق من دخول الطلاب التجريبيين الثمانية بالمعرّف والبريد والأرقام العربية.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
from verify_login import client, get, post, token
for i in range(1,9):
    for identity in [f'2026900{i}', f'demo.student{i}@example.test', f'2026900{i}'.translate(str.maketrans('0123456789','٠١٢٣٤٥٦٧٨٩'))]:
        c=client();_,body=get(c,'/Login')
        url,body=post(c,'/Login',{'Identifier':identity,'Password':'Demo@2026!','__RequestVerificationToken':token(body)})
        assert 'data-role="student"' in body,(identity,url)
        print(identity,'OK')
