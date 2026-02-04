namespace EBookStore.Web.Models.Enum
{
    public static class FileHelper
    {
        private static readonly string[] AllowedExtensions =
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        private const long MaxFileSize = 5 * 1024 * 1024; // 5 MB

        public static async Task<string> Save(IFormFile file, string folder)
        {
            if (file == null || file.Length == 0)
                throw new Exception("Invalid file.");

            var extension = Path.GetExtension(file.FileName).ToLower();

            if (!AllowedExtensions.Contains(extension))
                throw new Exception("Only image files are allowed.");

            if (file.Length > MaxFileSize)
                throw new Exception("File size exceeds 5 MB.");

            // wwwroot/uploads/cms
            var rootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "upload", folder);

            if (!Directory.Exists(rootPath))
                Directory.CreateDirectory(rootPath);

            var fileName = $"{Guid.NewGuid()}{extension}";
            var filePath = Path.Combine(rootPath, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            // Return relative path to save in DB
            return $"/upload/{folder}/{fileName}";
        }

        public static void Delete(string? filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return;

            var fullPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                filePath.TrimStart('/')
            );

            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
    }
}
