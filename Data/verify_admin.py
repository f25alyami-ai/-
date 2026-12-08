# اختبار قديم لدورة الإدارة والعلاقات؛ يتضمن توقعات سابقة تسمح للمدرس بالرصد فلا يعد معيار قبول للصلاحيات الحالية.
# يستخدم قاعدة البيانات بجانب المشروع؛ شغّله على نسخة اختبار لأن بعض العمليات تحفظ سجلات أو أوقات دخول.
# في اختبارات HTTP يأتي عنوان الموقع من verify_login.py؛ تأكد من مطابقته لنسخة القاعدة المستخدمة.
"""End-to-end checks using temporary, uniquely named records; removes only its own data."""
from verify_login import client, get, post, token
from urllib.error import HTTPError
import sqlite3, uuid
import html
from pathlib import Path

db=sqlite3.connect(Path(__file__).resolve().parents[1]/'App_Data/smart-follow-up.db')
tag='TEST_'+uuid.uuid4().hex[:10]
admin=client()
def login(c,identity):
    _,body=get(c,'/Login')
    return post(c,'/Login',{'Identifier':identity,'Password':'Demo@2026!','__RequestVerificationToken':token(body)})
login(admin,'admin@example.test')
def save(kind,values,edit=0):
    _,body=get(admin,'/Admin?Kind='+kind)
    fields={'Kind':kind,'EditId':str(edit),'__RequestVerificationToken':token(body)}
    fields.update({'Values['+k+']':str(v) for k,v in values.items()})
    _,body=post(admin,'/Admin',fields)
    assert 'role="status"' in body,kind+' failed'
def scalar(sql,*args):return db.execute(sql,args).fetchone()[0]
ids={}
try:
    for kind in ['users','departments','courses','teachers','sections','enrollments','advisors','permissions']:
        assert 'name="Kind"' in get(admin,'/Admin?Kind='+kind)[1]
    save('departments',{'Name':tag});ids['department']=scalar('SELECT Id FROM Departments WHERE Name=?',tag)
    for role in ['student','instructor']:
        save('users',{'FullName':tag+role,'Email':tag+role+'@example.test','UniversityIdentifier':tag+role,'Role':role,'DepartmentId':ids['department'],'Password':'Demo@2026!'})
        ids[role]=scalar('SELECT Id FROM Users WHERE Email=?',tag+role+'@example.test')
    save('courses',{'Name':tag,'Code':tag,'CreditHours':4,'DepartmentId':ids['department']});ids['course']=scalar('SELECT Id FROM Courses WHERE Code=?',tag)
    save('teachers',{'InstructorId':ids['instructor'],'CourseId':ids['course']})
    save('sections',{'CourseId':ids['course'],'SectionCode':tag,'Semester':'الأول','Year':2026,'InstructorId':ids['instructor']});ids['section']=scalar('SELECT Id FROM CourseSections WHERE SectionCode=?',tag)
    save('enrollments',{'StudentId':ids['student'],'SectionId':ids['section'],'Status':'active'})
    student=client();login(student,tag+'student');assert tag in get(student,'/')[1]
    teacher=client();login(teacher,tag+'instructor');assert tag in get(teacher,'/')[1]
    path='/Courses/'+str(ids['section'])+'/Assessments/New'
    assert 'name="Title"' in get(teacher,path)[1]
    _,body=get(teacher,path)
    url,body=post(teacher,path,{'Title':tag+' quiz','Type':'quiz','Date':'2026-09-19','MaxScore':'20','Weight':'10','__RequestVerificationToken':token(body)})
    ids['assessment']=scalar('SELECT Id FROM Assessments WHERE Title=?',tag+' quiz')
    grade_path='/Assessments/'+str(ids['assessment'])+'/Grades'
    _,body=post(teacher,grade_path,{'Scores['+str(ids['student'])+']':'17','__RequestVerificationToken':token(body)})
    _,body=get(student,'/')
    assert tag+' quiz' in body and '<td>17 / 20</td>' in body and '<td>85%</td>' in body
    post(student,'/?handler=Reflect',{'assessmentId':ids['assessment'],'level':'good','reason':tag+' reflection','__RequestVerificationToken':token(body)})
    assert tag+' reflection' in get(student,'/')[1]
    outsider=client();login(outsider,'student@example.test')
    assert tag+' quiz' not in get(outsider,'/')[1]
    print('New assessment, grade percentage, saved reflection and student isolation passed')
    assistant_path='/Assistant?CourseId='+str(ids['section'])
    _,body=get(student,assistant_path)
    assert tag+' quiz' in body and '85%' in body
    _,answer=post(student,'/Assistant',{'CourseId':ids['section'],'Target':'85','Question':'كم أحتاج لتحقيق هدفي؟','__RequestVerificationToken':token(body)})
    assert 'لا يمكن حساب' in html.unescape(answer)
    try:get(outsider,assistant_path);raise AssertionError('Assistant exposed another student course')
    except HTTPError as error:assert error.code==404
    # Complete assessment weights and verify required remaining score: 8.5 earned + 76.5 needed / 90 = 85%.
    db.execute("INSERT INTO Assessments(SectionId,Type,Title,Date,MaxScore,WeightPercentage) VALUES(?,'final',?,'2026-12-01',100,90)",(ids['section'],tag+' final'))
    ids['final']=db.execute('SELECT last_insert_rowid()').fetchone()[0];db.commit()
    _,body=get(student,assistant_path)
    _,answer=post(student,'/Assistant',{'CourseId':ids['section'],'Target':'85','Question':'كم أحتاج لتحقيق هدفي؟','__RequestVerificationToken':token(body)})
    assert '85%' in answer and 'تحتاج متوسطًا موزونًا' in html.unescape(answer)
    print('Assistant weighted average, incomplete weights, target calculation and access isolation passed')
    save('permissions',{'UserId':ids['instructor'],'Permission':'assessments','Allowed':0})
    try:get(teacher,path);raise AssertionError('Denied permission still usable')
    except HTTPError as error:assert error.code==404
    for c in [student,teacher]:
        try:
            _,body=get(c,'/Admin');assert 'name="Kind"' not in body
        except HTTPError as error:assert error.code in [403,404]
    assert db.execute('PRAGMA foreign_key_check').fetchall()==[]
    print('Admin creation, relationships, live course lists, permission revocation and access restrictions passed')
finally:
    # Only IDs created by this test are used in cleanup.
    if 'final' in ids:db.execute('DELETE FROM Assessments WHERE Id=?',(ids['final'],))
    if 'assessment' in ids:
        db.execute('DELETE FROM StudentReflections WHERE AssessmentId=?',(ids['assessment'],))
        db.execute('DELETE FROM Grades WHERE AssessmentId=?',(ids['assessment'],))
        db.execute('DELETE FROM Assessments WHERE Id=?',(ids['assessment'],))
    if 'section' in ids:
        db.execute('DELETE FROM Enrollments WHERE SectionId=?',(ids['section'],))
        db.execute('DELETE FROM CourseSections WHERE Id=?',(ids['section'],))
    if 'course' in ids:
        db.execute('DELETE FROM InstructorCourses WHERE CourseId=?',(ids['course'],))
        db.execute('DELETE FROM Courses WHERE Id=?',(ids['course'],))
    for role in ['student','instructor']:
        if role in ids:
            db.execute('DELETE FROM UserPermissions WHERE UserId=?',(ids[role],))
            db.execute('DELETE FROM Students WHERE Id=?',(ids[role],))
            db.execute('DELETE FROM Users WHERE Id=?',(ids[role],))
    if 'department' in ids:db.execute('DELETE FROM Departments WHERE Id=?',(ids['department'],))
    db.commit()
