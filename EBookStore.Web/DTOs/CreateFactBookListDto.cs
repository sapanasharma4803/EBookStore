namespace EBookStore.Web.DTOs
{
    public class CreateFactBookListDto
    {
        public int Id { get; set; } = 0;
        public int StateId { get; set; } = 0;
        public int DistrictId { get; set; } = 0;
        public string State { get; set; } = "";
        public string District { get; set; } = "";
        public string TemplateFormat { get; set; } = "";
        public string Version { get; set; } = "";
        public DateTime? CreateDate { get; set; } = DateTime.Now;
    }
}
