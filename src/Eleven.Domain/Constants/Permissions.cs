namespace Eleven.Domain.Constants;

public static class Permissions
{
    // Users
    public const string UsersRead = "users.read";
    public const string UsersWrite = "users.write";
    public const string UsersDelete = "users.delete";
    public const string UsersActivate = "users.activate";

    // Roles & Permissions
    public const string RolesManage = "roles.manage";

    // Instructors
    public const string InstructorsRead = "instructors.read";
    public const string InstructorsWrite = "instructors.write";
    public const string InstructorsDelete = "instructors.delete";

    // Courses
    public const string CoursesRead = "courses.read";
    public const string CoursesWrite = "courses.write";
    public const string CoursesDelete = "courses.delete";

    // Cohorts
    public const string CohortsRead = "cohorts.read";
    public const string CohortsWrite = "cohorts.write";
    public const string CohortsDelete = "cohorts.delete";

    // Sessions
    public const string SessionsRead = "sessions.read";
    public const string SessionsWrite = "sessions.write";
    public const string SessionsDelete = "sessions.delete";

    // Pricing & Packages & Discounts
    public const string PricingRead = "pricing.read";
    public const string PricingWrite = "pricing.write";
    public const string PricingDelete = "pricing.delete";

    public const string AdmissionsRead = "admissions.read";
    public const string AdmissionsApprove = "admissions.approve";
    public const string AdmissionsReject = "admissions.reject";
    public const string AdmissionsWaitlist = "admissions.waitlist";
    public const string AdmissionsCancel = "admissions.cancel";
    public const string AdmissionsReports = "admissions.reports";
    public const string PromotionsReports = "pricing.reports";

    // Enrollments
    public const string EnrollmentsRead = "enrollments.read";
    public const string EnrollmentsWrite = "enrollments.write";
    public const string EnrollmentsDelete = "enrollments.delete";

    // Payments
    public const string PaymentsRead = "payments.read";
    public const string PaymentsWrite = "payments.write";
    public const string PaymentsRefund = "payments.refund";

    // Content (CMS)
    public const string ContentRead = "content.read";
    public const string ContentWrite = "content.write";
    public const string ContentDelete = "content.delete";

    // Site Settings
    public const string SettingsRead = "settings.read";
    public const string SettingsWrite = "settings.write";
    public const string SiteSettingsManage = "site-settings.manage";

    // Gallery
    public const string GalleryManage = "gallery.manage";

    // Testimonials
    public const string TestimonialsManage = "testimonials.manage";

    // FAQ
    public const string FaqManage = "faq.manage";

    // Announcements
    public const string AnnouncementsRead = "announcements.read";
    public const string AnnouncementsWrite = "announcements.write";
    public const string AnnouncementsDelete = "announcements.delete";

    // Reports & Dashboard
    public const string ReportsView = "reports.view";

    // Files Admin
    public const string FilesAdmin = "files.admin";
    public const string FilesReadAny = "files.read.any";

    // Portal: Materials & Assignments (M6)
    public const string MaterialsManage = "materials.manage";
    public const string AssignmentsManage = "assignments.manage";
    public const string SubmissionsGrade = "submissions.grade";
    public const string CohortsAccessAny = "cohorts.access.any";

    // Portal: Attendance (M7)
    public const string AttendanceMark = "attendance.mark";
    public const string AttendanceRead = "attendance.read";
    public const string AttendanceOverride = "attendance.override";

    // Portal: Evaluations (M8)
    public const string RubricsManage = "rubrics.manage";
    public const string EvaluationsManage = "evaluations.manage";

    // Auditing (M11)
    public const string AuditRead = "audit.read";

    public static readonly IReadOnlyList<string> All =
    [
        UsersRead, UsersWrite, UsersDelete, UsersActivate,
        RolesManage,
        InstructorsRead, InstructorsWrite, InstructorsDelete,
        CoursesRead, CoursesWrite, CoursesDelete,
        CohortsRead, CohortsWrite, CohortsDelete,
        SessionsRead, SessionsWrite, SessionsDelete,
        PricingRead, PricingWrite, PricingDelete,
        AdmissionsRead, AdmissionsApprove, AdmissionsReject, AdmissionsWaitlist, AdmissionsCancel,
        AdmissionsReports, PromotionsReports,
        EnrollmentsRead, EnrollmentsWrite, EnrollmentsDelete,
        PaymentsRead, PaymentsWrite, PaymentsRefund,
        ContentRead, ContentWrite, ContentDelete,
        SettingsRead, SettingsWrite,
        SiteSettingsManage,
        GalleryManage,
        TestimonialsManage,
        FaqManage,
        AnnouncementsRead, AnnouncementsWrite, AnnouncementsDelete,
        ReportsView,
        FilesAdmin,
        FilesReadAny,
        MaterialsManage,
        AssignmentsManage,
        SubmissionsGrade,
        CohortsAccessAny,
        AttendanceMark,
        AttendanceRead,
        AttendanceOverride,
        RubricsManage,
        EvaluationsManage,
        AuditRead
    ];
}
