using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICreateFactBookService
    {
        Task<CreateFactBook?> GetByIdAsync(int id);
        Task AddAsync(CreateFactBook model);
        Task AddDetailsBulkAsync(List<CreateFactBookDetails> details);
        Task UpdateAsync(CreateFactBook model);
        Task DeleteAsync(int id);        

        Task<(List<CreateFactBookListDto> Items, int Total)> SearchAsync(
            int? stateId, int? districtId, int page, int pageSize);

        Task<string> GetNextVersionAsync(int stateId, int districtId, int templateId);

        Task UpdateExcelAsync(int id, string url);
        Task UpdateDocAsync(int id, string url);
        Task UpdateImageAsync(int id, string url);

        //Html Binding and PDF Creation        
        Task<List<FactBookRenderVM>> GetFactbookRenderData(int stateId, int districtId);
    }
}
