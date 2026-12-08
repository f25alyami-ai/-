// محرك التحليل المحلي: حسابات وقواعد قابلة للتفسير، وليس نموذجًا توليديًا أو تدريبًا آليًا.
// يحمل فقط تسجيلات الطالب النشطة، ولا يعتبر الدرجة غير المرصودة صفرًا.
// متوسط المقرر موزون بالتقييمات المرصودة فقط؛ حساب الهدف النهائي يتطلب اكتمال توزيع الأوزان إلى 100%.
namespace SmartFollowUp.Data;

/// <summary>Explainable analysis of the signed-in student's recorded assessments.</summary>
public sealed class AcademicAssistant(AcademicDatabase database)
{
    public record Assessment(int Id,string Title,string Type,string Date,double Maximum,double Weight,double? Score,string Reflection)
    { public double? Percentage => Score / Maximum * 100; }
    public sealed class Course
    {
        public int Id {get;init;}
        public string Name {get;init;}="";
        public string Term {get;init;}="";
        public string Section {get;init;}="";
        public List<Assessment> Items {get;}=[];
        public List<Assessment> Graded=>Items.Where(x=>x.Score.HasValue).ToList();
        public double GradedWeight=>Graded.Sum(x=>x.Weight);
        public double TotalWeight=>Items.Sum(x=>x.Weight);
        public double Earned=>Graded.Sum(x=>x.Score!.Value/x.Maximum*x.Weight);
        public double? Average=>GradedWeight>0?Earned/GradedWeight*100:null;
        public Assessment? Weakest=>Graded.OrderBy(x=>x.Percentage).FirstOrDefault();
        public string Trend
        {
            get
            {
                var group=Graded.GroupBy(x=>x.Type).Where(g=>g.Select(x=>x.Date).Distinct().Count()>=3).OrderByDescending(g=>g.Max(x=>x.Date)).FirstOrDefault();
                if(group is null)return "لا توجد ثلاثة تقييمات مرصودة من النوع نفسه في تواريخ مختلفة لقياس اتجاه الأداء.";
                var points=group.GroupBy(x=>x.Date).OrderBy(g=>g.Key).TakeLast(3).Select(g=>g.Average(x=>x.Percentage!.Value)).ToArray();
                var change=points[2]-points[0];
                var pattern=points[2]<points[1]&&points[1]<points[0]&&change<=-10?"تراجع متتابع":points[2]>points[1]&&points[1]>points[0]&&change>=10?"تحسن متتابع":"تذبذب أو تغير محدود";
                return $"{pattern} في آخر ثلاث نتائج من نوع {TypeName(group.Key)}: {points[0]:0.#}% ثم {points[1]:0.#}% ثم {points[2]:0.#}%. المقارنة إشارة للمراجعة وليست حكمًا على صعوبة التقييمات.";
            }
        }
        // يحسب النسبة المطلوبة في الوزن المتبقي للوصول إلى الهدف؛ لا يعامل درجة لم تُرصد باعتبارها صفرًا.
        public string Target(double target)
        {
            if(Math.Abs(TotalWeight-100)>0.001)return $"لا يمكن حساب المطلوب للوصول إلى {target:0.#}% بدقة: مجموع أوزان التقييمات المسجلة {TotalWeight:0.#}%، ويجب اكتمال توزيع 100% أولًا.";
            var remaining=100-GradedWeight;
            if(remaining<0.001)return $"كل الأوزان مرصودة. النتيجة المحسوبة {Earned:0.#}%، والهدف {target:0.#}%.";
            var required=(target-Earned)/remaining*100;
            if(required>100)return $"الهدف {target:0.#}% غير ممكن حسابيًا ضمن التوزيع الحالي؛ حتى 100% في المتبقي ترفع النتيجة إلى {Earned+remaining:0.#}%. ناقش خيارات الدعم الأكاديمي مع المدرس.";
            if(required<=0)return $"رصيد الدرجات الحالي {Earned:0.#} نقطة يحقق هدف {target:0.#}% حسابيًا، مع بقاء {remaining:0.#}% من الأوزان دون رصد.";
            return $"تحتاج متوسطًا موزونًا لا يقل عن {required:0.##}% في الأوزان غير المرصودة ({remaining:0.#}%) للوصول إلى {target:0.#}%. رصيدك الحالي {Earned:0.#} نقطة من 100. الحساب يفترض بقاء الدرجات والأوزان كما هي.";
        }
    }
    // يجمع تسجيلات الطالب ودرجاته وانعكاساته لاحتساب تحليل خاص به، وليس بيانات جميع الطلاب.
    public List<Course> Load(string studentId)
    {
        using var c=database.OpenConnection();using var q=c.CreateCommand();
        q.CommandText="""
        SELECT s.Id,c.Name,s.Semester,s.Year,a.Id,a.Title,a.Type,a.Date,a.MaxScore,a.WeightPercentage,g.Score,r.ReasonText,s.SectionCode
        FROM Enrollments e JOIN CourseSections s ON s.Id=e.SectionId JOIN Courses c ON c.Id=s.CourseId
        LEFT JOIN Assessments a ON a.SectionId=s.Id
        LEFT JOIN Grades g ON g.AssessmentId=a.Id AND g.StudentId=e.StudentId
        LEFT JOIN StudentReflections r ON r.AssessmentId=a.Id AND r.StudentId=e.StudentId
        WHERE e.StudentId=@user AND e.Status='active' ORDER BY s.Id,a.Date,a.Id
        """;
        q.Parameters.AddWithValue("@user",studentId);using var r=q.ExecuteReader();var result=new List<Course>();
        while(r.Read())
        {
            var course=result.FirstOrDefault(x=>x.Id==r.GetInt32(0));
            if(course is null){course=new(){Id=r.GetInt32(0),Name=r.GetString(1),Term=r.GetString(2)+" "+r.GetInt32(3),Section=r.GetString(12)};result.Add(course);}
            if(!r.IsDBNull(4))course.Items.Add(new(r.GetInt32(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetDouble(8),r.GetDouble(9),r.IsDBNull(10)?null:r.GetDouble(10),r.IsDBNull(11)?"":r.GetString(11)));
        }
        return result;
    }
    public static string TypeName(string type)=>type switch {"quiz"=>"الاختبارات القصيرة","midterm"=>"اختبارات منتصف الفصل","final"=>"الاختبارات النهائية","assignment"=>"الواجبات","project"=>"المشاريع",_=>type};
    // يختار إرشادات ثابتة بناءً على أضعف تقييم؛ هذه قواعد محلية وليست تدريبًا لنموذج توليدي.
    public static List<string> Plan(Course course)
    {
        if(course.Weakest is not {} weak)return ["ابدأ بمراجعة توصيف المقرر وخطة التقييم مع المدرس؛ لم تُرصد درجات تسمح باقتراح علاج مبني على النتائج بعد.","بعد أول تقييم، سجل انعكاسًا يوضح ما واجهته، ثم أعد فتح التحليل."];
        var recommendations=new List<string>{ $"ابدأ بتقييم «{weak.Title}» بتاريخ {weak.Date}: درجتك {weak.Score:0.#}/{weak.Maximum:0.#} ({weak.Percentage:0.#}%)، وهو أقل نسبة مرصودة في هذا المقرر." };
        recommendations.Add(weak.Type is "quiz" or "midterm" or "final"?"اليوم: صنّف أخطاء الاختبار إلى فهم مفهوم، أو تطبيق، أو إدارة وقت. اختر أكثر نوع تكرر وسجّل ثلاثة أمثلة عليه.":"اليوم: قارن عملك بمعايير التصحيح وحدّد البنود التي فقدت فيها الدرجات، واطلب توضيحًا للبنود غير المفهومة.");
        recommendations.Add("خلال اليومين المقبلين: خصّص جلستين، كل منهما 25 دقيقة، لمراجعة الأخطاء ثم حل أسئلة مشابهة دون الرجوع للحل.");
        recommendations.Add("في نهاية الأسبوع: أعد المحاولة بوقت محدد وسجّل الأخطاء المتبقية. قارن النتيجة بالتقييم القادم من النوع نفسه.");
        if(course.Average<60)recommendations.Add("متوسطك المرصود أقل من 60%: احجز لقاءً قريبًا مع المدرس أو المرشد، وخذ نماذج الأخطاء معك لتحديد دعم مناسب. هذه عتبة إرشادية وليست لائحة نجاح جامعية.");
        if(!string.IsNullOrWhiteSpace(weak.Reflection))recommendations.Add($"راجع أيضًا انعكاسك المسجل لهذا التقييم: «{weak.Reflection}». ناقش مع المدرس ما إذا كان يفسر النتيجة؛ لا يمكن استنتاج السبب من الدرجة وحدها.");
        return recommendations;
    }
}
