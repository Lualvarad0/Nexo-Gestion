namespace Nexo.Domain.Service;

public enum MessageChannel { Evolution, Email, Manual, Unavailable }

public static class OrderChannels
{
    public static string? Phone(string? raw)
    {
        var digits = string.Concat((raw ?? "").Where(char.IsAsciiDigit));
        if (digits.StartsWith("00", StringComparison.Ordinal)) digits = digits[2..];
        else if (digits.StartsWith('0')) digits = "593" + digits[1..];
        return digits.Length is >= 8 and <= 15 && !digits.StartsWith('0') ? digits : null;
    }

    public static MessageChannel Select(bool connected, string? phone, string? email) =>
        connected && Phone(phone) != null ? MessageChannel.Evolution :
        !string.IsNullOrWhiteSpace(email) ? MessageChannel.Email :
        Phone(phone) != null ? MessageChannel.Manual : MessageChannel.Unavailable;
}
