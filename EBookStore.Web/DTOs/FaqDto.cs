namespace EBookStore.Web.DTOs
{
    public class FaqDto
    {
        public int Id {  get; set; }
        public string? Question { get; set; }
        public string? Answer { get; set; }
        public Int16 IsActive { get; set; }
    }
}
