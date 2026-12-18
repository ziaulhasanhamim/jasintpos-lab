using JASIntStoreManagement.Client.DTOs;

namespace JASIntStoreManagement.Services;

internal static class FinanceProfit
{
    public static decimal Net(ClosingTotals totals) =>
        totals.Revenue - totals.Cogs + totals.DeliveryIncome + totals.DeliveryFines + totals.ServicingProfit - totals.Expenses - totals.Salaries
        + totals.StockVariance + CashVariance(totals);

    public static decimal CashVariance(ClosingTotals totals) => totals.Difference
        ?? (totals.CountedCash is { } counted ? counted - totals.ClosingCash : totals.CashVariance);
}
