# يفحص سلامة SQLite والعلاقات ورفض الدرجات غير الصالحة؛ محاولات التعديل تتبعها rollback.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
"""Run with Python 3 after starting the application. All trial writes roll back."""
import sqlite3
from pathlib import Path

path = Path(__file__).resolve().parents[1] / 'App_Data' / 'smart-follow-up.db'
assert path.exists(), 'Start the ASP.NET application first'
with sqlite3.connect(path) as connection:
    connection.execute('PRAGMA foreign_keys=ON')
    assert connection.execute('PRAGMA integrity_check').fetchall() == [('ok',)]
    assert connection.execute('PRAGMA foreign_key_check').fetchall() == []
    for sql in [
        'UPDATE Grades SET Score=101 WHERE Id=1',
        'INSERT INTO Grades(AssessmentId,StudentId,Score,EnteredBy) VALUES(1,1,72,2)',
        "INSERT INTO Notifications(UserId,Title,Body,Type) VALUES(999,'test','test','alert')",
    ]:
        try:
            connection.execute(sql)
        except sqlite3.IntegrityError as error:
            print('Correctly rejected:', error)
        else:
            raise AssertionError('Invalid record accepted')
        finally:
            connection.rollback()
    print('Integrity and relationships OK; users:', connection.execute('SELECT COUNT(*) FROM Users').fetchone()[0])
