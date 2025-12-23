
namespace EBookStore.Web.Helper
{
  public static class PaginationHelper
  {
    public static (int startPage, int endPage) GetPaginationRange(int totalCount, int pageNumber = 1, int pageSize = PaginationOptions.DefaultPageSize,  int showPageNumber = 4)
    {
      // Ensure totalCount is non-negative and calculate total pages
      var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));

      // Edge case: if there are no pages, return a default range
      if (totalPages == 1)
      {
        return (1, 1);
      }

      // Calculate the start and end page
      var startPage = pageNumber - (showPageNumber / 2);
      var endPage = pageNumber + (showPageNumber / 2);

      // Ensure the page range doesn't go out of bounds
      if (startPage < 1)
      {
        startPage = 1;
        endPage = Math.Min(showPageNumber, totalPages);
      }

      if (endPage > totalPages)
      {
        endPage = totalPages;
        startPage = Math.Max(1, totalPages - showPageNumber);
      }
      return (startPage, endPage);
    }

  }

}
