namespace EBookStore.Web.Service.Interfaces
{
    public interface IUserService
    {
        public bool VerifyPassword(string inputPassword, string storedHashedPassword);
        public string HashPassword(string inputPassword);
    }
}
