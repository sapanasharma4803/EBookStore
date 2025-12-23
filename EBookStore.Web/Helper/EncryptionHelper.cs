using System.Security.Cryptography;
using System.Text;

namespace EBookStore.Web.Helper
{
  public class EncryptionSettings
  {
    public string Key { get; set; }
  }
  public static class EncryptionHelper
  {
    private static string _encryptionKey;

    public static void SetEncryptionKey(string key)
    {
      _encryptionKey = key;
    }
    public static byte[] EncryptStringToBytes(string plainText)
    {
      using var aes = Aes.Create();
      var key = Encoding.UTF8.GetBytes(_encryptionKey.PadRight(32).Substring(0, 32));
      aes.Key = key;
      aes.GenerateIV();

      using var encryptor = aes.CreateEncryptor();
      var plainBytes = Encoding.UTF8.GetBytes(plainText);
      var encrypted = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);

      // Return IV + encrypted data
      return aes.IV.Concat(encrypted).ToArray();
    }

    public static string DecryptBytesToString(byte[] cipherData)
    {
      using var aes = Aes.Create();
      var key = Encoding.UTF8.GetBytes(_encryptionKey.PadRight(32).Substring(0, 32));
      aes.Key = key;

      var iv = cipherData.Take(16).ToArray();
      var cipherBytes = cipherData.Skip(16).ToArray();
      aes.IV = iv;

      using var decryptor = aes.CreateDecryptor();
      var decrypted = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
      return Encoding.UTF8.GetString(decrypted);
    }
  }

}
