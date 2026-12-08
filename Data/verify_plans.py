# يتحقق من الخطط اليومية والأسبوعية والشهرية وتاريخ الإنجاز وصلاحيات القراءة وعزل الطلاب.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
import sqlite3, uuid
from pathlib import Path
from urllib.error import HTTPError
from verify_login import client,get,post,token
db=sqlite3.connect(Path(__file__).resolve().parents[1]/'App_Data/smart-follow-up.db')
mark='plan-test-'+uuid.uuid4().hex
db.execute("INSERT INTO StudentReflections(StudentId,AssessmentId,PerformanceLevel,ReasonText) SELECT 1,a.Id,'good',? FROM Assessments a JOIN CourseSections s ON s.Id=a.SectionId WHERE s.InstructorId=2 AND NOT EXISTS(SELECT 1 FROM StudentReflections r WHERE r.StudentId=1 AND r.AssessmentId=a.Id) LIMIT 1",(mark,))
db.commit();rid=db.execute('SELECT Id FROM StudentReflections WHERE ReasonText=?',(mark,)).fetchone()[0]
def login(i):
 c=client();_,b=get(c,'/Login');post(c,'/Login',{'Identifier':i,'Password':'Demo@2026!','__RequestVerificationToken':token(b)});return c
try:
 for ident in ['20260002','20260001']:
  c=login(ident)
  for period in ['daily','weekly','monthly']:
   _,b=get(c,f'/Reflections/{rid}');post(c,f'/Reflections/{rid}?handler=Step',{'stepTitle':mark,'period':period,'dueDate':'2026-10-01','__RequestVerificationToken':token(b)})
 assert db.execute('SELECT count(*) FROM ImprovementSteps WHERE ReflectionId=?',(rid,)).fetchone()[0]==6
 sid=db.execute('SELECT Id FROM ImprovementSteps WHERE ReflectionId=?',(rid,)).fetchone()[0]
 c=login('20260001');_,b=get(c,f'/Reflections/{rid}')
 for done in [1,0]:post(c,f'/Reflections/{rid}?handler=Progress',{'stepId':sid,'done':done,'note':mark,'__RequestVerificationToken':token(b)})
 assert db.execute('SELECT count(*) FROM ImprovementProgress WHERE StepId=?',(sid,)).fetchone()[0]==2
 section=db.execute('SELECT a.SectionId FROM StudentReflections r JOIN Assessments a ON a.Id=r.AssessmentId WHERE r.Id=?',(rid,)).fetchone()[0]
 c=login('20260001');_,assistant=get(c,f'/Assistant?CourseId={section}')
 assert mark in assistant and f'/Reflections/{rid}' in assistant
 _,answer=post(c,'/Assistant',{'CourseId':section,'Question':'كيف أتقدم في خطوات الخطة؟','Target':85,'__RequestVerificationToken':token(assistant)})
 assert mark in answer
 db.execute('INSERT INTO ReflectionReplies(ReflectionId,SenderId,Body) VALUES(?,2,?)',(rid,mark+'-teacher-advice'));db.commit()
 _,assistant=get(c,f'/Assistant?CourseId={section}');assert mark+'-teacher-advice' in assistant
 _,other=get(login('20269001'),f'/Assistant?CourseId={section}');assert mark not in other
 for ident in ['20260003','20260004']:
  c=login(ident);_,b=get(c,f'/Reflections/{rid}');assert 'name="stepTitle"' not in b
  for handler in ['Step','Progress','']:
   _,home=get(c,'/')
   try:post(c,f'/Reflections/{rid}?handler={handler}',{'__RequestVerificationToken':token(home),'stepTitle':mark,'period':'daily','dueDate':'2026-10-01','stepId':sid,'done':1,'Body':mark});raise AssertionError('Write allowed')
   except HTTPError as e:assert e.code==403
 c=login('20269001')
 try:get(c,f'/Reflections/{rid}');raise AssertionError('Other student allowed')
 except HTTPError as e:assert e.code==404
 print('Shared plans, all periods, progress history, observer read-only and student isolation passed')
finally:
 db.execute('DELETE FROM ReflectionReplies WHERE ReflectionId=? AND Body=?',(rid,mark+'-teacher-advice'))
 db.execute('DELETE FROM ImprovementProgress WHERE StepId IN (SELECT Id FROM ImprovementSteps WHERE ReflectionId=?)',(rid,));db.execute('DELETE FROM ImprovementSteps WHERE ReflectionId=?',(rid,));db.execute('DELETE FROM StudentReflections WHERE Id=? AND ReasonText=?',(rid,mark));db.commit();db.close()
