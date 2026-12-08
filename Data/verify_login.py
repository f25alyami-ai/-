# يفحص دخول الأدوار الأربعة بالمعرّف والبريد والخروج ورفض كلمة مرور خاطئة. يُنفذ أيضًا عند استيراده في الاختبارات الأخرى.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
import urllib.request, urllib.parse, http.cookiejar, re

base = 'http://127.0.0.1:5088'
def client():
    return urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
def token(body):
    return re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', body).group(1)
def get(c, path):
    r = c.open(base + path)
    return r.geturl(), r.read().decode()
def post(c, path, fields):
    r = c.open(base + path, urllib.parse.urlencode(fields).encode())
    return r.geturl(), r.read().decode()

for i, role in enumerate(['student', 'instructor', 'advisor', 'admin'], 1):
    for identifier in [f'2026000{i}', f'{role}@example.test']:
        c = client()
        url, body = get(c, '/')
        assert '/Login' in url
        url, body = post(c, '/Login', {'Identifier': identifier, 'Password': 'Demo@2026!', '__RequestVerificationToken': token(body)})
        assert f'data-role="{role}"' in body, (identifier, url)
        assert 'id="roleSelect"' not in body
        url, body = post(c, '/Logout', {'__RequestVerificationToken': token(body)})
        assert '/Login' in url
        assert '/Login' in get(c, '/')[0]
    print(role, 'ID + email login and logout passed')
c = client()
_, body = get(c, '/Login')
url, body = post(c, '/Login', {'Identifier':'20260001','Password':'wrong','__RequestVerificationToken':token(body)})
assert '/Login' in url and 'data-role=' not in body
print('Wrong password rejected')
