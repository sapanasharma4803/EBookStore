using EBookStore.Web.Models.Enum;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Models
{
    public class BookPrice
    {
        public int Id { get; set; }

        public int BookId { get; set; }
        public Book Book { get; set; } = null!;

        public FormatType? BookType { get; set; }

        public Currency Currency { get; set; }

        [Precision(18, 2)]
        public decimal Price { get; set; }

        [Precision(18, 2)]
        public decimal SalePrice { get; set; }

        public bool IsActive { get; set; } = true;
    }
}
