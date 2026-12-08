// منطق إدارة المستخدمين والأقسام والمقررات والشعب والعلاقات؛ محمي بدور مدير النظام.
// Kind يختار شاشة الإدارة، وFields يحدد حقولها، وValues يحمل القيم القادمة من النموذج.
// التحقق والحفظ على الخادم ضروريان حتى لو عدّل المستخدم الصفحة في المتصفح.
// جداول العلاقات (المدرسون والصلاحيات والإرشاد) بعمود Id جديد في SQL Server بدل rowid.
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using SmartFollowUp.Data;

namespace SmartFollowUp.Pages;

[Authorize(Roles="admin")]
public class AdminModel(AcademicDatabase database) : PageModel
{
    public static readonly Dictionary<string,string> Tabs = new() { ["users"]="المستخدمون والأدوار",["departments"]="الأقسام الأكاديمية",["courses"]="المقررات والساعات",["teachers"]="المدرسون والمقررات",["sections"]="الشعب والمدرسون",["enrollments"]="تسجيل الطلاب",["advisors"]="الإرشاد الأكاديمي" };
    public static readonly Dictionary<string,string> Roles = new() { ["student"]="طالب",["instructor"]="عضو هيئة تدريس",["advisor"]="مرشد أكاديمي",["admin"]="مدير النظام" };
    [BindProperty(SupportsGet=true)] public string Kind {get;set;}="users";
    [BindProperty(SupportsGet=true)] public int EditId {get;set;}
    [BindProperty] public Dictionary<string,string> Values {get;set;} = [];
    [TempData] public string? Notice {get;set;}
    public List<Dictionary<string,string>> Rows {get;set;}=[];
    public List<Field> Fields {get;set;}=[];
    public record Field(string Key,string Label,string Type="text", Dictionary<string,string>? Options=null,bool Required=true);
    // يحوّل نتائج الاستعلام إلى صفوف بأسماء الأعمدة كي تستخدمها شاشة الإدارة المشتركة.
    private List<Dictionary<string,string>> Read(string sql)
    {
        using var c=database.OpenConnection(); using var q=c.CreateCommand(); q.CommandText=sql;
        using var r=q.ExecuteReader(); var rows=new List<Dictionary<string,string>>();
        while(r.Read()){var row=new Dictionary<string,string>();for(int i=0;i<r.FieldCount;i++)row[r.GetName(i)]=r.IsDBNull(i)?"":Convert.ToString(r.GetValue(i))!;rows.Add(row);}return rows;
    }
    private Dictionary<string,string> Options(string sql)=>Read(sql).ToDictionary(r=>r["Id"],r=>r["Name"]);
    // يتحقق من نوع صفحة الإدارة قبل تحميل نموذج الإضافة أو السجل المطلوب تعديله.
    public IActionResult OnGet()
    {
        if(!Tabs.ContainsKey(Kind))return NotFound();
        Load();
        if(EditId>0){var row=Rows.FirstOrDefault(r=>r["Id"]==EditId.ToString());if(row is null)return NotFound();Values=new(row);}
        return Page();
    }
    // يبني الحقول والقوائم من قاعدة البيانات؛ الخيارات المتاحة تختلف حسب الكيان الذي يديره المستخدم.
    private void Load()
    {
        var departments=Options("SELECT Id,Name FROM dbo.Departments ORDER BY Name");
        var courses=Options("SELECT Id,Code + N' — ' + Name AS Name FROM dbo.Courses ORDER BY Code");
        var teachers=Options("SELECT Id,FullName AS Name FROM dbo.Users WHERE Role='instructor' ORDER BY FullName");
        var students=Options("SELECT u.Id,u.FullName + N' · ' + s.UniversityId AS Name FROM dbo.Users u JOIN dbo.Students s ON s.Id=u.Id WHERE u.Role='student' ORDER BY u.FullName");
        var sections=Options("SELECT s.Id,c.Code + N' / ' + s.SectionCode + N' / ' + s.Semester + N' ' + CAST(s.Year AS NVARCHAR(10)) AS Name FROM dbo.CourseSections s JOIN dbo.Courses c ON c.Id=s.CourseId ORDER BY s.Year DESC,c.Code");
        string sql;
        switch(Kind)
        {
            case "users":
                Fields=[new("FullName","الاسم الكامل"),new("Email","البريد الإلكتروني","email"),new("UniversityIdentifier","المعرّف الجامعي"),new("Role","الدور","select",Roles),new("DepartmentId","القسم","select",departments),new("Password","كلمة المرور (8 أحرف على الأقل، تُطلب للحساب الجديد فقط)","password",null,EditId==0)];
                sql="SELECT Id,FullName,Email,UniversityIdentifier,Role,DepartmentId FROM dbo.Users ORDER BY Id DESC";break;
            case "departments": Fields=[new("Name","اسم القسم")];sql="SELECT Id,Name FROM dbo.Departments ORDER BY Name";break;
            case "courses": Fields=[new("Code","رمز المقرر"),new("Name","اسم المقرر"),new("CreditHours","الساعات الأكاديمية","number"),new("DepartmentId","القسم الأكاديمي","select",departments)];sql="SELECT Id,Code,Name,CreditHours,DepartmentId FROM dbo.Courses ORDER BY Code";break;
            case "teachers": Fields=[new("InstructorId","المدرس","select",teachers),new("CourseId","المقرر","select",courses)];sql="SELECT Id,InstructorId,CourseId FROM dbo.InstructorCourses";break;
            case "sections": Fields=[new("CourseId","المقرر","select",courses),new("SectionCode","رمز الشعبة"),new("Semester","الفصل","select",new(){["الأول"]="الأول",["الثاني"]="الثاني",["الصيفي"]="الصيفي"}),new("Year","السنة الأكاديمية","number"),new("InstructorId","المدرس (يجب ربطه بالمقرر أولًا)","select",teachers)];sql="SELECT Id,CourseId,SectionCode,Semester,Year,InstructorId FROM dbo.CourseSections ORDER BY Id DESC";break;
            case "enrollments": Fields=[new("StudentId","الطالب","select",students),new("SectionId","الشعبة","select",sections),new("Status","حالة التسجيل","select",new(){["active"]="منتظم",["withdrawn"]="منسحب",["excused"]="معتذر"})];sql="SELECT Id,StudentId,SectionId,Status FROM dbo.Enrollments ORDER BY Id DESC";break;
            case "advisors": Fields=[new("AdvisorId","المرشد","select",Options("SELECT Id,FullName AS Name FROM dbo.Users WHERE Role='advisor'")),new("StudentId","الطالب","select",students)];sql="SELECT Id,AdvisorId,StudentId FROM dbo.AdvisorAssignments";break;
            default: Fields=[new("UserId","عضو هيئة التدريس","select",teachers),new("Permission","الصلاحية","select",new(){["assessments"]="إنشاء التقييمات",["grades"]="إدخال وتعديل الدرجات"}),new("Allowed","الحالة","select",new(){["1"]="مسموح",["0"]="غير مسموح"})];sql="SELECT Id,UserId,Permission,Allowed FROM dbo.UserPermissions";break;
        }
        Rows=Read(sql);
    }
    public string Display(Field f,string value)=> f.Options is not null && f.Options.TryGetValue(value,out var label)?label:value;
    private string V(string key)=>Values.GetValueOrDefault(key,"").Trim();
    // يتحقق من القيم والعلاقات ثم يحفظ داخل معاملة مع سجل تدقيق؛ أسماء الجداول والحقول تأتي من قائمة داخلية محددة.
    public IActionResult OnPost()
    {
        if(!Tabs.ContainsKey(Kind))return NotFound();Load();
        foreach(var f in Fields)
        {
            if(f.Required&&string.IsNullOrWhiteSpace(V(f.Key)))ModelState.AddModelError("",$"أدخل {f.Label}.");
            if(f.Options is not null&&!f.Options.ContainsKey(V(f.Key)))ModelState.AddModelError("","اختيار غير صالح: "+f.Label);
            if(V(f.Key).Length>200)ModelState.AddModelError("","النص المدخل أطول من المسموح.");
        }
        if(!ModelState.IsValid)return Page();
        using var c=database.OpenConnection();using var tx=c.BeginTransaction();
        object? Q(string sql, params (string,object)[] args){using var q=c.CreateCommand();q.Transaction=tx;q.CommandText=sql;foreach(var (k,v) in args)q.Parameters.AddWithValue(k,v);return q.ExecuteScalar();}
        void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
        try
        {
            var table=Kind switch{"users"=>"dbo.Users","departments"=>"dbo.Departments","courses"=>"dbo.Courses","teachers"=>"dbo.InstructorCourses","sections"=>"dbo.CourseSections","enrollments"=>"dbo.Enrollments","advisors"=>"dbo.AdvisorAssignments",_=>"dbo.UserPermissions"};
            if(EditId>0)Require(Q($"SELECT Id FROM {table} WHERE Id=@id",("@id",EditId)) is not null,"السجل غير موجود.");
            if(Kind=="users")
            {
                Require(new EmailAddressAttribute().IsValid(V("Email")),"البريد الإلكتروني غير صالح.");
                Require(!V("UniversityIdentifier").Contains('@'),"المعرّف الجامعي لا يمكن أن يحتوي @.");
                Require(EditId>0||V("Password").Length>=8,"كلمة المرور يجب أن تتكون من 8 أحرف على الأقل.");
                var previous=Q("SELECT Role FROM dbo.Users WHERE Id=@id",("@id",EditId)) as string;
                if(previous is not null && previous!=V("Role"))
                {
                    Require(EditId.ToString()!=User.FindFirstValue(ClaimTypes.NameIdentifier),"لا يمكنك تغيير دور حسابك الحالي.");
                    Require(Convert.ToInt64(Q("SELECT (SELECT COUNT(*) FROM dbo.Enrollments WHERE StudentId=@id)+(SELECT COUNT(*) FROM dbo.Grades WHERE StudentId=@id)+(SELECT COUNT(*) FROM dbo.StudentReflections WHERE StudentId=@id)+(SELECT COUNT(*) FROM dbo.CourseSections WHERE InstructorId=@id)+(SELECT COUNT(*) FROM dbo.InstructorCourses WHERE InstructorId=@id)+(SELECT COUNT(*) FROM dbo.AdvisorAssignments WHERE AdvisorId=@id OR StudentId=@id)",("@id",EditId)))==0,"هذا المستخدم مرتبط بسجلات أكاديمية. نظّم علاقاته قبل تغيير دوره.");
                    Q("DELETE FROM dbo.UserPermissions WHERE UserId=@id",("@id",EditId));
                    if(previous=="student")Q("DELETE FROM dbo.Students WHERE Id=@id",("@id",EditId));
                }
            }
            if(Kind=="courses")Require(int.TryParse(V("CreditHours"),out var hours)&&hours>=1&&hours<=12,"عدد الساعات يجب أن يكون بين 1 و12.");
            if(Kind=="sections")
            {
                Require(int.TryParse(V("Year"),out var year)&&year>=2000&&year<=2200,"أدخل سنة صحيحة بين 2000 و2200.");
                Require(Q("SELECT 1 FROM dbo.InstructorCourses WHERE InstructorId=@teacher AND CourseId=@course",("@teacher",V("InstructorId")),("@course",V("CourseId"))) is not null,"اربط المدرس بالمقرر من تبويب المدرسين والمقررات أولًا.");
                if(EditId>0)Require(Convert.ToString(Q("SELECT CourseId FROM dbo.CourseSections WHERE Id=@id",("@id",EditId)))==V("CourseId"),"لا يمكن تغيير مقرر شعبة قائمة؛ أنشئ شعبة جديدة للمقرر الآخر.");
            }
            if(Kind=="teachers"&&EditId>0)
                Require(Convert.ToInt64(Q("SELECT COUNT(*) FROM dbo.CourseSections s JOIN dbo.InstructorCourses i ON i.InstructorId=s.InstructorId AND i.CourseId=s.CourseId WHERE i.Id=@id",("@id",EditId)))==0,"هذا الربط مستخدم في شعبة. غيّر مدرس الشعبة قبل تعديل الربط.");
            if(Kind=="enrollments"&&EditId>0)
            {
                Require(Q("SELECT 1 FROM dbo.Enrollments WHERE Id=@id AND StudentId=@student AND SectionId=@section",("@id",EditId),("@student",V("StudentId")),("@section",V("SectionId"))) is not null,"لتغيير الطالب أو الشعبة أنشئ تسجيلًا جديدًا؛ يمكنك تعديل حالة التسجيل الحالي.");
            }
            var columns=Fields.Where(f=>f.Key!="Password").Select(f=>f.Key).ToList();
            var args=columns.Select(k=>("@"+k,(object)V(k))).ToList();
            if(Kind=="users"&&(EditId==0||V("Password").Length>0))
            {Require(V("Password").Length>=8,"كلمة المرور يجب أن تتكون من 8 أحرف على الأقل.");columns.Add("PasswordHash");args.Add(("@PasswordHash",new PasswordHasher<string>().HashPassword(V("FullName"),V("Password"))));}
            if(EditId==0)
            {
                // SCOPE_IDENTITY يعيد المعرّف الجديد في الدفعة نفسها بدل RETURNING المتاح في SQLite فقط.
                var sql=$"INSERT INTO {table}({string.Join(',',columns)}) VALUES({string.Join(',',columns.Select(k=>"@"+k))}); SELECT CAST(SCOPE_IDENTITY() AS INT)";
                EditId=Convert.ToInt32(Q(sql,args.ToArray()));
            }
            else {args.Add(("@id",EditId));Q($"UPDATE {table} SET {string.Join(',',columns.Select(k=>k+"=@"+k))} WHERE Id=@id",args.ToArray());}
            if(Kind=="users"&&V("Role")=="student")Q("IF EXISTS(SELECT 1 FROM dbo.Students WHERE Id=@id) UPDATE dbo.Students SET UniversityId=@uid WHERE Id=@id ELSE INSERT INTO dbo.Students(Id,UniversityId,Level) VALUES(@id,@uid,1)",("@id",EditId),("@uid",V("UniversityIdentifier")));
            Q("INSERT INTO dbo.AdminAudit(ActorId,Action) VALUES(@actor,@action)",("@actor",User.FindFirstValue(ClaimTypes.NameIdentifier)!),("@action",$"Save {Kind} {EditId}"));
            tx.Commit();Notice="تم حفظ البيانات والعلاقات بنجاح.";return RedirectToPage(new{Kind});
        }
        catch(SqlException){ModelState.AddModelError("","تعذر الحفظ: السجل مكرر أو إحدى العلاقات غير صحيحة. تحقق من المعرّف والبريد والروابط المختارة.");}
        catch(InvalidOperationException ex){ModelState.AddModelError("",ex.Message);}
        return Page();
    }
}
