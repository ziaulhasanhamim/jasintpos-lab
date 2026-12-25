using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Shared.Enums;

namespace JASIntStoreManagement.Client.Services;

public interface IPaymentClearingClient
{
    Task<PaymentClearingPageData> ReadAsync(int? locationId = null, PaymentMethod? method = null, CancellationToken ct = default);
    Task<IReadOnlyList<ClearingSaleItemDto>> GetUnsettledSalesAsync(int locationId, PaymentMethod method, CancellationToken ct = default);
    Task<int> RecordPayoutAsync(RecordPayoutInput input, CancellationToken ct = default);
}
