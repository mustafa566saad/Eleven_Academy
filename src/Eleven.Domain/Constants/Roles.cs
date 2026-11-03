namespace Eleven.Domain.Constants;

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Admin = "Admin";
    public const string Instructor = "Instructor";
    public const string Student = "Student";

    public static readonly IReadOnlyList<string> All =
    [
        SuperAdmin,
        Admin,
        Instructor,
        Student
    ];
}

