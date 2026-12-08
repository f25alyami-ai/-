# يتحقق من نطاق بيانات اللوحة وحالات التسجيل وعدد التقييمات المتبقية ومنع التحديث غير المسموح.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
"""Run against the local development server. Database checks are rolled back."""
import html
import re
import sqlite3
from urllib.error import HTTPError
from pathlib import Path
from verify_login import client, get, post, token

db = sqlite3.connect(Path(__file__).resolve().parents[1] / 'App_Data/smart-follow-up.db')
assert db.execute('PRAGMA integrity_check').fetchone()[0] == 'ok'
assert not db.execute('PRAGMA foreign_key_check').fetchall()
assert db.execute('SELECT 1 FROM SchemaVersions WHERE Version=4').fetchone()
enrollment = db.execute('SELECT Id, Status FROM Enrollments LIMIT 1').fetchone()
try:
    for status in ['active', 'withdrawn', 'excused']:
        db.execute('UPDATE Enrollments SET Status=? WHERE Id=?', (status, enrollment[0]))
        assert db.execute('SELECT Status FROM Enrollments WHERE Id=?', (enrollment[0],)).fetchone()[0] == status
finally:
    db.rollback()

for identifier, role in [('20260001', 'student'), ('20260002', 'instructor'), ('20260003', 'advisor'), ('20260004', 'admin')]:
    c = client()
    _, body = get(c, '/Login')
    _, body = post(c, '/Login', {'Identifier': identifier, 'Password': 'Demo@2026!', '__RequestVerificationToken': token(body)})
    page = html.unescape(body)
    courses = page.split('<section id="courses"')[1].split('</section>')[0]
    assessments = page.split('<section id="assessments"')[1].split('</section>')[0]
    assert ('<th>المدرس</th>' in courses) == (role != 'instructor')
    assert ('<th>حالة التقييم</th>' in assessments) == (role == 'instructor')
    assert 'تفاصيل أداء الطلاب' in page and 'مستوى الحضور' in page
    if role == 'instructor':
        expected = db.execute("SELECT a.Id, COUNT(e.Id), SUM(CASE WHEN e.Id IS NOT NULL AND g.Id IS NULL THEN 1 ELSE 0 END) FROM Assessments a JOIN CourseSections s ON s.Id=a.SectionId LEFT JOIN Enrollments e ON e.SectionId=s.Id AND e.Status='active' LEFT JOIN Grades g ON g.AssessmentId=a.Id AND g.StudentId=e.StudentId WHERE s.InstructorId=2 GROUP BY a.Id").fetchall()
        for _, count, remaining in expected:
            assert f'{remaining} من {count} طلاب' in assessments
    if role == 'admin':
        assert all(f'value="{s}"' in page for s in ['active','withdrawn','excused'])
        _, admin_page = get(c, '/Admin?Kind=enrollments')
        assert 'معتذر' in html.unescape(admin_page)
    else:
        assert 'name="enrollmentId"' not in page
        try:
            url, result = post(c, '/?handler=Enrollment', {'enrollmentId': enrollment[0], 'status': 'excused', '__RequestVerificationToken': token(body)})
            assert '/Login' in url or 'AccessDenied' in url
        except HTTPError as error:
            assert error.code == 403 or (error.code == 404 and 'AccessDenied' in error.url)
    print(role, 'dashboard checks passed')
assert db.execute('SELECT Status FROM Enrollments WHERE Id=?', (enrollment[0],)).fetchone()[0] == enrollment[1]
db.close()
print('Migration, status constraints, role UI, grading counts and unauthorized updates passed')
