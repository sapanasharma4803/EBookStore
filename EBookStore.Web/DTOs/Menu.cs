namespace EBookStore.Web.DTOs
{
    public class Menu
    {
        public int Id { get; set; }
        public string MenuName { get; set; } = null!;
        public string MenuUrl { get; set; } = null!;
        public string? MenuType { get; set; }
        public Int32 ParentId { get; set; } = 0;
        public Int32 MenuPriority { get; set; } = 0;

        public List<Menu> Children { get; set; } = new();
    }
}
