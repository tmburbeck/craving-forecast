namespace CravingForecast.Core.Contracts
{
    /// <summary>Changing the password asks for the current one, so a borrowed, signed-in phone can't do it.</summary>
    public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
}

namespace CravingForecast.Core.Presentation
{
    /// <summary>The words of the account screen, on every device.</summary>
    public static class AccountText
    {
        public const string Title = "Your account";
        public const string Link = "Your data and password";

        public const string DataTitle = "Download your data";
        public const string DataLead = "Everything Salus keeps about you, in one file. It opens in any text app, and other apps can read it too.";
        public const string DataCare = "It holds your check-ins and answers, so keep it somewhere private.";
        public const string Download = "Download my data";

        public const string PasswordTitle = "Change your password";
        public const string PasswordLead = "Your other devices will ask you to sign in again within the hour.";
        public const string Current = "Current password";
        public const string New = "New password";
        public const string Hint = "At least 10 characters. A short phrase is easy to remember.";
        public const string Save = "Save new password";
        public const string Saved = "Password changed. You're still signed in here.";
        public const string NeedCurrent = "Enter your current password.";
        public const string TooShort = "Use at least 10 characters.";
        public const int Shortest = 10;
    }
}
