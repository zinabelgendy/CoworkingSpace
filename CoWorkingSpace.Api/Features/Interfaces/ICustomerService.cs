using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Dto;

namespace CoWorkingSpace.Api.Features.Interfaces
{
    public interface ICustomerService
    {
        Task<CustomerListResponse> ListAsync(CustomerQuery query);
        Task<List<CustomerDto>> SearchAsync(string? q);                       // check-in search
        Task<CustomerMatchDto?> FindMatchAsync(string? name, string? phone, string? phoneCode);
        Task<Result<CustomerDto>> GetAsync(int id);                           // the customer card
        Task<Result<CustomerDto>> CreateAsync(CreateCustomerRequest req);
        Task<Result> UpdateAsync(int id, UpdateCustomerRequest req);
    }
}
