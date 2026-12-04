using System.Text;

namespace AmbulanceDispatchDesktop.Data;

internal static class PasswordPolicy
{
    public static void Validate(string password)
    {
        var byteCount = Encoding.UTF8.GetByteCount(password);
        if (byteCount < 12 || byteCount > 72 ||
            !password.Any(char.IsLower) ||
            !password.Any(char.IsUpper) ||
            !password.Any(char.IsDigit) ||
            !password.Any(character => !char.IsLetterOrDigit(character)))
        {
            throw new InvalidOperationException("Password must be 12-72 UTF-8 bytes and include lowercase, uppercase, numeric, and symbol characters.");
        }
    }
}
