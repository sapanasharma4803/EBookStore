namespace EBookStore.Web.DTOs
{
    public class BookStateDto
    {
        public int Id { get; set; }
        public int StateId { get; set; }
        public int? DistrictId { get; set; }
        public string? ImageUrl { get; set; }
    }
}
