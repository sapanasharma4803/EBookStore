using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using System.Security.Cryptography;
using System.Text;

namespace EBookStore.Web.Service
{
    public class CcAvenuePaymentService : IPaymentService
    {
        private readonly IConfiguration _configuration;

        public CcAvenuePaymentService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        // ── CreateEncryptedRequest ────────────────────────────
        // Real user billing data pass karo — "Test User" nahi
        public string CreateEncryptedRequest(
            decimal amount, string orderId, UserBillingInfo billing)
        {
            // Config se lo — appsettings.json mein rakho
            var merchantId = _configuration["CcAvenue:MerchantId"]
                              ?? throw new InvalidOperationException("CcAvenue:MerchantId missing in config");
            var workingKey = _configuration["CcAvenue:WorkingKey"]
                              ?? throw new InvalidOperationException("CcAvenue:WorkingKey missing in config");
            var redirectUrl = _configuration["CcAvenue:RedirectUrl"]
                              ?? throw new InvalidOperationException("CcAvenue:RedirectUrl missing in config");
            var cancelUrl = _configuration["CcAvenue:CancelUrl"]
                              ?? throw new InvalidOperationException("CcAvenue:CancelUrl missing in config");

            string data =
                $"merchant_id={UrlEncode(merchantId)}" +
                $"&order_id={UrlEncode(orderId)}" +
                $"&currency=INR" +
                $"&amount={UrlEncode(amount.ToString("0.00"))}" +
                $"&redirect_url={UrlEncode(redirectUrl)}" +
                $"&cancel_url={UrlEncode(cancelUrl)}" +
                $"&language=EN" +
                $"&billing_name={UrlEncode(billing.Name)}" +
                $"&billing_email={UrlEncode(billing.Email)}" +
                $"&billing_tel={UrlEncode(billing.Phone)}" +
                $"&billing_address={UrlEncode(billing.Address)}" +
                $"&billing_city={UrlEncode(billing.City)}" +
                $"&billing_state={UrlEncode(billing.State)}" +
                $"&billing_zip={UrlEncode(billing.ZipCode)}" +
                $"&billing_country={UrlEncode(billing.Country)}";

            return Encrypt(data, workingKey);
        }

        // ── Decrypt (instance method for DI) ─────────────────
        public string Decrypt(string cipherText)
        {
            var workingKey = _configuration["CcAvenue:WorkingKey"]
                             ?? throw new InvalidOperationException("CcAvenue:WorkingKey missing in config");
            return Decrypt(cipherText, workingKey);
        }

        // ── Static Encrypt (AES-128 CBC + MD5 key) ───────────
        // CCAvenue ka exact algorithm — kuch bhi mat badlo
        public static string Encrypt(string plainText, string workingKey)
        {
            byte[] key = MD5.HashData(Encoding.UTF8.GetBytes(workingKey));
            byte[] iv =
            {
                0x00, 0x01, 0x02, 0x03,
                0x04, 0x05, 0x06, 0x07,
                0x08, 0x09, 0x0a, 0x0b,
                0x0c, 0x0d, 0x0e, 0x0f
            };

            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);

            using Aes aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var encryptor = aes.CreateEncryptor();
            byte[] encrypted = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);

            return BytesToHex(encrypted);
        }

        // ── Static Decrypt ────────────────────────────────────
        public static string Decrypt(string cipherText, string workingKey)
        {
            byte[] key = MD5.HashData(Encoding.UTF8.GetBytes(workingKey));
            byte[] iv =
            {
                0x00, 0x01, 0x02, 0x03,
                0x04, 0x05, 0x06, 0x07,
                0x08, 0x09, 0x0a, 0x0b,
                0x0c, 0x0d, 0x0e, 0x0f
            };

            byte[] cipherBytes = HexToBytes(cipherText);

            using Aes aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var decryptor = aes.CreateDecryptor();
            byte[] decrypted = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);

            return Encoding.UTF8.GetString(decrypted);
        }

        // ── Helpers ───────────────────────────────────────────
        private static string BytesToHex(byte[] bytes)
        {
            var sb = new StringBuilder();
            foreach (byte b in bytes)
                sb.AppendFormat("{0:x2}", b);
            return sb.ToString();
        }

        private static byte[] HexToBytes(string str)
        {
            int len = str.Length;
            byte[] bytes = new byte[len / 2];
            for (int i = 0; i < len; i += 2)
                bytes[i / 2] = Convert.ToByte(str.Substring(i, 2), 16);
            return bytes;
        }

        private static string UrlEncode(string? value) =>
            Uri.EscapeDataString(value ?? "");
    }
}