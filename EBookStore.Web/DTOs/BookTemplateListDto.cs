namespace EBookStore.Web.DTOs
{
    public class BookTemplateListDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string TemplateFormat { get; set; } = "";
        public bool IsActive { get; set; }
    }
}
