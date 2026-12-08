// صفحة المساعد متاحة لدور الطالب؛ بيانات التحليل تأتي من تسجيلاته المسموحة فقط.
// تدعم الرد المحلي وقناة Groq للحسابات التجريبية بعد الموافقة الصريحة.
// الرد المحلي يختار موضوعًا بالكلمات المفتاحية ولا يستخدم ذاكرة محادثة توليدية.
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;
namespace SmartFollowUp.Pages;
[Authorize(Roles="student")]
public class AssistantModel(AcademicDatabase database,GroqAssistant groq):PageModel
{
    public List<AcademicAssistant.Course> Courses {get;private set;}=[];
    public AcademicAssistant.Course? Selected {get;private set;}
    [BindProperty(SupportsGet=true)] public int? CourseId {get;set;}
    [BindProperty,Range(0,100)] public double Target {get;set;}=85;
    [BindProperty,StringLength(500)] public string? Question {get;set;}
    public string? Answer {get;private set;}
    public string? ExternalAnswer {get;private set;}
    public bool GroqConfigured=>groq.Configured;
    public bool DemoAllowed=>groq.IsDemo(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    // يعيد الرد للمحادثة دون تحميل الصفحة كاملة؛ الوضع الخارجي يتطلب حسابًا تجريبيًا مسموحًا وموافقة الطالب.
    public async Task<IActionResult> OnPostChatAsync(bool consent,string? history,string mode="local"){
        if(!Load()||Selected is null)return NotFound();
        if(!ModelState.IsValid||string.IsNullOrWhiteSpace(Question)||(history?.Length??0)>3000)return BadRequest();
        if(mode=="groq"){
            if(!DemoAllowed||!consent)return StatusCode(403);
            var reply=await groq.Analyze(User.FindFirstValue(ClaimTypes.NameIdentifier)!,Selected,FollowUp,HttpContext.RequestAborted,Question,history);
            return new JsonResult(new{answer=reply,source="Groq"});
        }
        if(mode!="local")return BadRequest();
        OnPost();return new JsonResult(new{answer=Answer,source="تحليل محلي"});
    }
    // مسار إرسال النموذج الكامل إلى Groq؛ يطبق شروط الموافقة نفسها ولا يتجاوز قيود المحادثة.
    public async Task<IActionResult> OnPostGroqAsync(bool consent){
        if(!Load())return NotFound();
        if(!DemoAllowed)return StatusCode(403);
        if(!consent){ExternalAnswer="يلزم الموافقة على إرسال البيانات التجريبية إلى Groq.";return Page();}
        if(Selected is not null)ExternalAnswer=await groq.Analyze(User.FindFirstValue(ClaimTypes.NameIdentifier)!,Selected,FollowUp,HttpContext.RequestAborted);
        return Page();
    }
    public List<string> Steps {get;private set;}=[];
    public AssistantFollowUp FollowUp {get;private set;}=new();
    // يحمّل مقررات الطالب المنتظم بها ويحدد المقرر المختار، ثم يربط تحليل الدرجات بخطوات المتابعة.
    private bool Load()
    {
        Courses=new AcademicAssistant(database).Load(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        Selected=CourseId.HasValue?Courses.FirstOrDefault(c=>c.Id==CourseId):Courses.OrderBy(c=>c.Average??double.MaxValue).FirstOrDefault();
        if(CourseId.HasValue&&Selected is null)return false;
        CourseId=Selected?.Id;
        if(Selected is not null){
            FollowUp=AssistantFollowUp.Load(database,User.FindFirstValue(ClaimTypes.NameIdentifier)!,Selected.Id);
            Steps=FollowUp.Recommendations();
            Steps.AddRange(FollowUp.ConversationAnalysis());
            if(FollowUp.Suggestions.FirstOrDefault() is {} advice)Steps.Add($"آخر رد لمدرسك ({advice.Author}): {advice.Text}");
            Steps.AddRange(AcademicAssistant.Plan(Selected).Select(s=>"اقتراح عام مكمل، لا يستبدل خطة المدرس: "+s));
        }
        return true;
    }
    public IActionResult OnGet()=>Load()?Page():NotFound();
    // يختار نوع الرد المحلي من موضوع السؤال: هدف أو اتجاه درجات أو خطة أو تقدم؛ لا يجري اتصالًا خارجيًا.
    public IActionResult OnPost()
    {
        if(!Load())return NotFound();
        if(!double.IsFinite(Target))ModelState.AddModelError("Target","أدخل نسبة بين صفر و100.");
        if(!ModelState.IsValid||Selected is null)return Page();
        var question=(Question??"").Trim();
        if(question.Contains("محادث")||question.Contains("رسائل"))Answer=string.Join("\n",FollowUp.ConversationAnalysis());
        else if(question.Contains("تقدم")||question.Contains("إنجاز")||question.Contains("انجاز")||question.Contains("مدرس")||question.Contains("معلم")||question.Contains("خطوات"))Answer=string.Join("\n",new[]{FollowUp.Summary}.Concat(Steps));
        else if(question.Contains("هدف")||question.Contains("احتاج")||question.Contains("أحتاج")||question.Contains("اصل")||question.Contains("أصل"))Answer=Selected.Target(Target);
        else if(question.Contains("تراجع")||question.Contains("تحسن")||question.Contains("تطور"))Answer=Selected.Trend;
        else if(question.Contains("خطة")||question.Contains("خطه")||question.Contains("حل")||question.Contains("ضعف")||question.Contains("اذاكر")||question.Contains("أذاكر"))Answer=string.Join("\n",Steps);
        else Answer=$"تحليل {Selected.Name}: "+(Selected.Average.HasValue?$"متوسطك الموزون في التقييمات المرصودة {Selected.Average:0.#}%، وتغطي هذه النتائج {Selected.GradedWeight:0.#}% من وزن المقرر. ":"لم ترصد درجات بعد. ")+"يمكنني شرح اتجاه الأداء أو عرض خطة مذاكرة أو حساب هدفك. اختر أحد الأسئلة المقترحة؛ الأسئلة خارج هذه الموضوعات غير مدعومة حاليًا.";
        return Page();
    }
}
