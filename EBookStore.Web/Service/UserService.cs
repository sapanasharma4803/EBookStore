using EBookStore.Web.Service.Interfaces;

namespace EBookStore.Web.Service
{
    public class UserService : IUserService
    {
        // BCrypt used for password 
        public bool VerifyPassword(string inputPassword, string storedHashedPassword)
        {
            return BCrypt.Net.BCrypt.Verify(inputPassword, storedHashedPassword);
        }

        public string HashPassword(string inputPassword)
        {
            return BCrypt.Net.BCrypt.HashPassword(inputPassword);
        }
    }
}
