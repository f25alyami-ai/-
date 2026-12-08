# ينشئ رسائل اختبار مؤقتة ويتحقق من التنبيه وارتباطه بالانعكاس وعزل المستخدمين ثم ينظف سجلاته.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
import sqlite3, uuid, html
from pathlib import Path
from urllib.error import HTTPError
from verify_login import client, get, post, token

db=sqlite3.connect(Path(__file__).resolve().parents[1]/'App_Data/smart-follow-up.db')
mark='chat-test-'+uuid.uuid4().hex
row=db.execute('SELECT Id FROM StudentReflections WHERE StudentId=1 LIMIT 1').fetchone()
created=False
if not row:
    db.execute("INSERT INTO StudentReflections(StudentId,AssessmentId,PerformanceLevel,ReasonText) VALUES(1,1,'good',?)",(mark,))
    row=(db.execute('SELECT last_insert_rowid()').fetchone()[0],); db.commit(); created=True
rid=row[0]
def login(identifier):
    c=client();_,body=get(c,'/Login');post(c,'/Login',{'Identifier':identifier,'Password':'Demo@2026!','__RequestVerificationToken':token(body)});return c
notifications=[]
try:
    for identity,recipient in [('20260002',1),('20260001',2)]:
        c=login(identity);_,body=get(c,f'/Reflections/{rid}')
        _,result=post(c,f'/Reflections/{rid}',{'Body':mark,'__RequestVerificationToken':token(body)})
        assert mark in result
        notification=db.execute('SELECT n.Id FROM Notifications n JOIN ReflectionReplyNotifications r ON r.NotificationId=n.Id WHERE r.ReflectionId=? AND n.UserId=? ORDER BY n.Id DESC',(rid,recipient)).fetchone()[0]
        notifications.append(notification)
        _,dashboard=get(login('20260001' if recipient==1 else '20260002'),'/')
        assert f'/Reflections/{rid}' in dashboard
    c=login('20269001');_,body=get(c,'/')
    for action in [lambda:get(c,f'/Reflections/{rid}'),lambda:post(c,f'/Reflections/{rid}',{'Body':mark,'__RequestVerificationToken':token(body)})]:
        try: action();raise AssertionError('Unauthorized access')
        except HTTPError as error: assert error.code==404
    print('Teacher/student replies, notification links and unauthorized GET/POST passed')
finally:
    for nid in notifications:
        db.execute('DELETE FROM ReflectionReplyNotifications WHERE NotificationId=?',(nid,))
        db.execute('DELETE FROM Notifications WHERE Id=?',(nid,))
    db.execute('DELETE FROM ReflectionReplies WHERE ReflectionId=? AND Body=?',(rid,mark))
    if created: db.execute('DELETE FROM StudentReflections WHERE Id=? AND ReasonText=?',(rid,mark))
    db.commit();db.close()
