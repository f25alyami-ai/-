# يضيف 300 سجل اصطناعي من توصيات ورسائل وخطوات موزعة على الطلاب؛ يستخدم علامة تشغيل ونسخة احتياطية لمنع التكرار.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
"""Add exactly 300 labeled demonstration records once; never overwrite existing data."""
import sqlite3, datetime
from pathlib import Path
path=Path(__file__).resolve().parents[1]/'App_Data/smart-follow-up.db'
db=sqlite3.connect(path);db.execute('PRAGMA foreign_keys=ON')
backup=sqlite3.connect(path.with_name('before-chat-demo-'+datetime.datetime.now().strftime('%Y%m%d%H%M%S%f')+'.bak'))
db.backup(backup);backup.close()
scenarios=[('أواجه صعوبة في فهم المفاهيم الأساسية','راجع المفاهيم ثم اشرح مثالًا بكلماتك','تلخيص مفهوم وحل مثال'),('أحتاج إلى تنظيم الوقت للمذاكرة','قسّم وقت المذاكرة إلى جلسات قصيرة مع استراحة','جلسة مراجعة لمدة 25 دقيقة'),('أخطئ في حل المسائل التطبيقية','حل المسائل بالتدرج وسجل سبب كل خطأ','حل ثلاث مسائل ومراجعة الأخطاء'),('أحتاج مراجعة قبل الاختبار','ابدأ بأسئلة قصيرة ثم راجع المواضيع الأضعف','اختبار ذاتي من خمسة أسئلة'),('أحتاج توضيح ملاحظات المدرس','ناقش السؤال المحدد في الساعات المكتبية','تجهيز سؤالين للساعات المكتبية')]
with db:
 db.execute('CREATE TABLE IF NOT EXISTS ConversationDemoRuns(Name TEXT PRIMARY KEY,CreatedAt TEXT DEFAULT CURRENT_TIMESTAMP)')
 if db.execute("SELECT 1 FROM ConversationDemoRuns WHERE Name='conversations-300-v1'").fetchone():
  print('Already seeded; no duplicates added');raise SystemExit()
 links=db.execute("SELECT e.StudentId,s.Id,s.InstructorId,MIN(a.Id) FROM Enrollments e JOIN Users u ON u.Id=e.StudentId JOIN CourseSections s ON s.Id=e.SectionId JOIN Assessments a ON a.SectionId=s.Id WHERE e.Status='active' AND (u.Email='student@example.test' OR u.Email GLOB 'demo.student[1-8]@example.test') GROUP BY e.StudentId,s.Id ORDER BY e.StudentId,s.Id").fetchall()
 assert len({x[0] for x in links})>=2,'Need several demo students'
 for i in range(100):
  student,section,teacher,assessment=links[i%len(links)]
  db.execute("INSERT OR IGNORE INTO StudentReflections(StudentId,AssessmentId,PerformanceLevel,ReasonText) VALUES(?,?,'weak','[تجريبي] أريد تحسين أدائي ومتابعة خطة المذاكرة')",(student,assessment))
  rid=db.execute('SELECT Id FROM StudentReflections WHERE StudentId=? AND AssessmentId=?',(student,assessment)).fetchone()[0]
  issue,advice,step=scenarios[i%len(scenarios)]
  label=f'[تجريبي {i+1:03}] '
  db.execute('INSERT INTO ReflectionReplies(ReflectionId,SenderId,Body) VALUES(?,?,?)',(rid,student,label+issue))
  db.execute('INSERT INTO ReflectionReplies(ReflectionId,SenderId,Body) VALUES(?,?,?)',(rid,teacher,label+advice))
  due=(datetime.date.today()+datetime.timedelta(days=(i%15)-5)).isoformat()
  db.execute('INSERT INTO ImprovementSteps(ReflectionId,CreatedBy,Title,Period,DueDate) VALUES(?,?,?,?,?)',(rid,teacher,label+step,['daily','weekly','monthly'][i%3],due))
 db.execute("INSERT INTO ConversationDemoRuns(Name) VALUES('conversations-300-v1')")
 assert not db.execute('PRAGMA foreign_key_check').fetchall()
print(f'Added 100 recommendations + 100 student messages + 100 steps across {len({x[0] for x in links})} students. Supporting reflections created only where absent.')
db.close()
