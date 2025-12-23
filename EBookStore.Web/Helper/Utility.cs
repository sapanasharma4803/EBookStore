using System.Text;
using System.Security.Cryptography;

namespace EBookStore.Web.Helper
{
  public static class Utility
  {

    public static string GenerateSecureRandomNumber(int digits)
    {
      using (var rng = RandomNumberGenerator.Create())
      {
        byte[] data = new byte[4];
        rng.GetBytes(data);
        int number = BitConverter.ToInt32(data, 0) % (int)Math.Pow(10, digits);
        return Math.Abs(number).ToString("D" + digits); // Ensure the number is positive and padded to the required number of digits
      }
    }

    public static string HashOtp(string otp)
    {
      using (var sha256 = SHA256.Create())
      {
        byte[] bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(otp));
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < bytes.Length; i++)
        {
          builder.Append(bytes[i].ToString("x2"));
        }
        return builder.ToString();
      }
    }
    public static string FormatNumber(this decimal num)
    {
      if (num >= 1_000_000_000)
        return (num / 1_000_000_000M).ToString("0.#") + "B";
      if (num >= 1_000_000)
        return (num / 1_000_000M).ToString("0.#") + "M";
      if (num >= 1_000)
        return (num / 1_000M).ToString("0.#") + "K";

      return num.ToString();
    }
    public static string FormatIntNumber(this int num)
    {
      if (num >= 1_000_000_000)
        return (num / 1_000_000_000D).ToString("0.#") + "B";
      if (num >= 1_000_000)
        return (num / 1_000_000D).ToString("0.#") + "M";
      if (num >= 1_000)
        return (num / 1_000D).ToString("0.#") + "K";

      return num.ToString();
    }
  }
}
