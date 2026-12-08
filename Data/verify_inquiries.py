# اختبار مستقل على خادم وقاعدة اختبار فقط؛ لا تستخدمه على بيانات حقيقية.
import sys, sqlite3, urllib.request, urllib.parse, http.cookiejar, re
from urllib.error import HTTPError
base, database = sys.argv[1:3]
def client(identifier):
    c = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    html = c.open(base+'/Login').read().decode()
    send(c, '/Login', Identifier=identifier, Password='Demo@2026!', __RequestVerificationToken=token(html))
    return c
def token(html):
    return re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', html).group(1)
def send(c, path, **fields):
    return c.open(base+path, urllib.parse.urlencode(fields).encode()).read().decode()
def rejected(c, path, code, fields=None):
    try:
        c.open(base+path, None if fields is None else urllib.parse.urlencode(fields).encode())
        raise AssertionError('Request unexpectedly accepted')
    except HTTPError as e: assert e.code == code, e.code
student, advisor = client('20260001'), client('20260003')
path = '/Inquiries?StudentId=1&AdvisorId=3'
html = student.open(base+path).read().decode()
message = 'private-inquiry-<script>alert(1)</script>'
send(student, path, StudentId=1, AdvisorId=3, Body=message, __RequestVerificationToken=token(html))
html = advisor.open(base+path).read().decode()
assert '&lt;script&gt;' in html and '<script>alert(1)</script>' not in html
send(advisor, path, StudentId=1, AdvisorId=3, Body='advisor-reply', __RequestVerificationToken=token(html))
assert 'advisor-reply' in student.open(base+path).read().decode()
db = sqlite3.connect(database)
assert all(message not in row[0] and 'advisor-reply' not in row[0] for row in db.execute('SELECT Ciphertext FROM InquiryMessages'))
rejected(student, '/Inquiries?StudentId=999&AdvisorId=3', 404)
rejected(student, path, 400, dict(StudentId=1, AdvisorId=3, Body='csrf'))
db.execute('DELETE FROM AdvisorAssignments WHERE StudentId=1 AND AdvisorId=3'); db.commit()
rejected(advisor, path, 404)
rejected(student, path, 404)
db.execute('INSERT INTO AdvisorAssignments VALUES(3,1)'); db.commit()
response = student.open(base+path)
assert 'no-store' in response.headers['Cache-Control']
print('PASS: two-way chat, encrypted storage, XSS encoding, ownership, CSRF, revoked assignment, no-store')
