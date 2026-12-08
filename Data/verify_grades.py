# اختبار قديم لحدود الدرجات؛ يبدأ بحساب مدرس رغم أن الرصد أصبح محصورًا بالمدير.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
from verify_login import client, get, post, token
from urllib.error import HTTPError
import sqlite3
from pathlib import Path

c=client()
_,body=get(c,'/Login')
post(c,'/Login',{'Identifier':'instructor@example.test','Password':'Demo@2026!','__RequestVerificationToken':token(body)})
_,body=get(c,'/Courses/1/Assessments/New')
assert 'name="Title"' in body
_,body=post(c,'/Courses/1/Assessments/New',{'Title':'Validation test','Type':'quiz','Date':'2026-09-18','MaxScore':'20','Weight':'101','__RequestVerificationToken':token(body)})
assert 'name="Title"' in body
db=sqlite3.connect(Path(__file__).resolve().parents[1]/'App_Data/smart-follow-up.db')
score=db.execute('SELECT Score FROM Grades WHERE AssessmentId=1 AND StudentId=1').fetchone()[0]
_,body=get(c,'/Assessments/1/Grades')
assert 'name="Scores[1]"' in body
_,body=post(c,'/Assessments/1/Grades',{'Scores[1]':'101','__RequestVerificationToken':token(body)})
assert db.execute('SELECT Score FROM Grades WHERE AssessmentId=1 AND StudentId=1').fetchone()[0]==score
_,body=post(c,'/Assessments/1/Grades',{'Scores[1]':str(score),'__RequestVerificationToken':token(body)})
assert 'role="status"' in body
student=client()
_,body=get(student,'/Login')
post(student,'/Login',{'Identifier':'student@example.test','Password':'Demo@2026!','__RequestVerificationToken':token(body)})
for path in ['/Assessments/1/Grades','/Courses/1/Assessments/New']:
    try: get(student,path);raise AssertionError('Student access allowed')
    except HTTPError as e: assert e.code==404
print('Grade persistence, invalid score/weight, and student access checks passed')
