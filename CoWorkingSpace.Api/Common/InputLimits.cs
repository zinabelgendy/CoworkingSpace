namespace CoWorkingSpace.Api.Common;

// Longest text the API accepts for each kind of field.
public static class InputLimits
{
    public const int Name = 100;
    public const int Phone = 30;
    public const int PhoneCode = 8;
    public const int Area = 200;
    public const int Unit = 30;
    /// <summary>The most branches one workspace can have besides itself: 3 places in all.</summary>
    public const int Branches = 2;
}
