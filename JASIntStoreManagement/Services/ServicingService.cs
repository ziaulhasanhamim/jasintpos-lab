using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Shared.Enums;
using JASIntStoreManagement.Shared.Security;
using JASIntStoreManagement.Persistence;
using JASIntStoreManagement.Persistence.Entities;

namespace JASIntStoreManagement.Services;

public sealed class ServicingService(IServiceScopeFactory scopes, IConfiguration configuration, HybridCache? cache = null)
{
    public async Task<IReadOnlyList<TechnicianDto>> GetTechniciansAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var query = db.Technicians.AsNoTracking().Where(t => !t.IsDeleted);
        if (!includeArchived)
        {
            query = query.Where(t => !t.IsArchived);
        }

        return await query
            .OrderBy(t => t.Name)
            .Select(t => new TechnicianDto(
                t.Id,
                t.Name,
                t.Phone,
                t.DefaultCommissionRate,
                t.IsArchived,
                t.LocationId,
                t.Location != null ? t.Location.Name : "Unassigned",
                t.ServicingEntries.Count(j => !j.IsVoided),
                t.ServicingEntries.Where(j => !j.IsVoided).Sum(j => (decimal?)j.ShopProfit + j.TechnicianCut) ?? 0m,
                t.ServicingEntries.Where(j => !j.IsVoided).Sum(j => (decimal?)j.TechnicianCut) ?? 0m))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<StockLocationOption>> GetLocationsAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.StockLocations
            .Where(loc => loc.CanSell && !loc.IsDeleted)
            .OrderBy(loc => loc.Name)
            .Select(loc => new StockLocationOption(loc.Id, loc.Name))
            .ToListAsync(ct);
    }

    public async Task<int> SaveTechnicianAsync(ClaimsPrincipal actor, TechnicianInput input, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            throw new ValidationException("Technician name is required.");
        }

        if (input.LocationId <= 0)
        {
            throw new ValidationException("Please assign a store location to the technician.");
        }

        if (input.DefaultCommissionRate < 0 || input.DefaultCommissionRate > 100)
        {
            throw new ValidationException("Commission rate must be between 0% and 100%.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actorId = await StoreAccess.RequireAsync(db, actor, AppPolicies.ManageServicing, ct);

        var locationExists = await db.StockLocations.AnyAsync(l => l.Id == input.LocationId && !l.IsDeleted, ct);
        if (!locationExists)
        {
            throw new ValidationException("Selected store location is invalid.");
        }

        var normalized = NameNormalization.Normalize(input.Name);

        var duplicate = await db.Technicians
            .AnyAsync(t => t.Id != input.Id && !t.IsDeleted && t.NormalizedName == normalized, ct);
        if (duplicate)
        {
            throw new ValidationException($"A technician with name '{input.Name}' already exists.");
        }

        Technician technician;
        if (input.Id is not null && input.Id.Value > 0)
        {
            var id = input.Id.Value;
            technician = await db.Technicians.FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted, ct)
                ?? throw new ValidationException("Technician not found.");

            technician.Name = input.Name.Trim();
            technician.NormalizedName = normalized;
            technician.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
            technician.LocationId = input.LocationId;
            technician.DefaultCommissionRate = input.DefaultCommissionRate;
            technician.IsArchived = input.IsArchived;
            technician.UpdatedAt = DateTimeOffset.UtcNow;
            technician.UpdatedByUserId = actorId;
        }
        else
        {
            technician = new Technician
            {
                Name = input.Name.Trim(),
                NormalizedName = normalized,
                Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim(),
                LocationId = input.LocationId,
                DefaultCommissionRate = input.DefaultCommissionRate,
                IsArchived = input.IsArchived,
                CreatedAt = DateTimeOffset.UtcNow,
                CreatedByUserId = actorId
            };
            db.Technicians.Add(technician);
        }

        await db.SaveChangesAsync(ct);
        return technician.Id;
    }

    public async Task<MobileServicingPageData> GetMobileServicingPageDataAsync(
        ClaimsPrincipal actor,
        int? locationId = null,
        CancellationToken ct = default,
        DateOnly? date = null)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actorId = await StoreAccess.RequireAsync(db, actor, AppRoles.SalesAssociate, ct);

        var workingDate = await AccountingCalendar.SelectedAsync(db, actorId, configuration, ct);
        var activeDate = date ?? workingDate;

        var locations = await db.StockLocations
            .Where(loc => loc.CanSell && !loc.IsDeleted)
            .OrderBy(loc => loc.Name)
            .Select(loc => new StockLocationOption(loc.Id, loc.Name))
            .ToListAsync(ct);

        var selectedLocationId = locationId;
        if (selectedLocationId == null)
        {
            var userLocation = await db.Users
                .Where(u => u.Id == actorId)
                .Select(u => u.CashLocationId)
                .SingleOrDefaultAsync(ct);
            selectedLocationId = userLocation ?? locations.FirstOrDefault()?.Id;
        }

        var technicians = await db.Technicians
            .Where(t => !t.IsDeleted && !t.IsArchived)
            .OrderBy(t => t.Name)
            .Select(t => new TechnicianDto(
                t.Id,
                t.Name,
                t.Phone,
                t.DefaultCommissionRate,
                t.IsArchived,
                t.LocationId,
                t.Location != null ? t.Location.Name : "Unassigned",
                t.ServicingEntries.Count(j => !j.IsVoided),
                t.ServicingEntries.Where(j => !j.IsVoided).Sum(j => (decimal?)j.ShopProfit + j.TechnicianCut) ?? 0m,
                t.ServicingEntries.Where(j => !j.IsVoided).Sum(j => (decimal?)j.TechnicianCut) ?? 0m))
            .ToListAsync(ct);

        var entriesQuery = db.MobileServicingEntries
            .AsNoTracking()
            .Include(j => j.Location)
            .Include(j => j.Technician)
            .Where(j => j.Date == activeDate);

        if (selectedLocationId.HasValue)
        {
            entriesQuery = entriesQuery.Where(j => j.LocationId == selectedLocationId.Value);
        }

        var entries = await entriesQuery
            .OrderByDescending(j => j.CreatedAt)
            .Select(j => new MobileServicingEntryDto(
                j.Id,
                j.Date,
                j.LocationId,
                j.Location != null ? j.Location.Name : "Unknown",
                j.TechnicianId,
                j.Technician != null ? j.Technician.Name : "Unknown",
                j.TotalAmount,
                j.TotalCost,
                j.CommissionRate,
                j.TotalAmount - j.TotalCost,
                j.TechnicianCut,
                j.ShopProfit,
                j.IsDeposited,
                j.DepositedAt,
                j.CreatedAt,
                j.Notes,
                j.IsVoided))
            .ToListAsync(ct);

        var activeEntries = entries.Where(e => !e.IsVoided).ToList();
        var totalAmount = activeEntries.Sum(e => e.TotalAmount);
        var totalCost = activeEntries.Sum(e => e.TotalCost);
        var totalProfit = activeEntries.Sum(e => e.Profit);
        var totalTechCut = activeEntries.Sum(e => e.TechnicianCut);
        var totalShopProfit = activeEntries.Sum(e => e.ShopProfit);
        var undepositedShopProfit = activeEntries.Where(e => !e.IsDeposited).Sum(e => e.ShopProfit);
        var depositedShopProfit = activeEntries.Where(e => e.IsDeposited).Sum(e => e.ShopProfit);

        var summary = new MobileServicingSummaryDto(
            TechnicianCount: activeEntries.Select(e => e.TechnicianId).Distinct().Count(),
            TotalServicingAmount: totalAmount,
            TotalCost: totalCost,
            TotalProfit: totalProfit,
            TotalTechnicianCut: totalTechCut,
            TotalShopProfit: totalShopProfit,
            UndepositedShopProfit: undepositedShopProfit,
            DepositedShopProfit: depositedShopProfit);

        var isAdmin = await CashDrawerService.IsAdminAsync(db, actorId, ct);
        return new MobileServicingPageData(
            Date: activeDate,
            LocationId: selectedLocationId,
            Locations: locations,
            Technicians: technicians,
            Entries: entries,
            Summary: summary,
            CanBackdate: isAdmin,
            WorkingDate: workingDate,
            IsAdmin: isAdmin);
    }

    public async Task<int> SaveMobileServicingEntryAsync(ClaimsPrincipal actor, MobileServicingEntryInput input, CancellationToken ct = default)
    {
        StoreAccess.Money(input.TotalAmount, "Total servicing amount");
        StoreAccess.Money(input.TotalCost, "Total servicing cost");
        if (input.Notes?.Length > 500)
        {
            throw new ValidationException("Notes cannot exceed 500 characters.");
        }
        if (input.TotalAmount < 0)
        {
            throw new ValidationException("Total servicing amount cannot be negative.");
        }

        if (input.TotalCost < 0)
        {
            throw new ValidationException("Total cost cannot be negative.");
        }

        if (input.TotalCost > input.TotalAmount)
        {
            throw new ValidationException("Total material/parts cost cannot exceed total servicing amount.");
        }

        if (input.CommissionRate < 0 || input.CommissionRate > 100)
        {
            throw new ValidationException("Commission rate must be between 0% and 100%.");
        }

        return await StoreOperation.RunAsync(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var actorId = await StoreAccess.RequireAsync(db, actor, AppRoles.SalesAssociate, ct);
            var isAdmin = await CashDrawerService.IsAdminAsync(db, actorId, ct);
            var today = AccountingCalendar.Today(configuration);
            var isDifferentDate = (input.Date != default && input.Date != today)
                || (input.TransactionTime.HasValue && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(input.TransactionTime.Value.ToUniversalTime(), AccountingCalendar.Zone(configuration)).DateTime) != today);
            var isBackdate = input.IsBackdate || isDifferentDate;
            if (isBackdate && !isAdmin)
            {
                throw new UnauthorizedAccessException("Only administrators can record backdated servicing entries.");
            }
            if (!input.IsBackdate)
            {
                input.TransactionTime = null;
            }
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var technician = await db.Technicians.FirstOrDefaultAsync(t => t.Id == input.TechnicianId && !t.IsDeleted, ct)
                ?? throw new ValidationException("Selected technician does not exist.");
            var entry = input.Id is > 0
                ? await db.MobileServicingEntries.Include(e => e.CashMovement)
                    .SingleOrDefaultAsync(e => e.Id == input.Id && !e.IsVoided, ct)
                    ?? throw new ValidationException("Servicing entry not found.")
                : null;
            if (entry != null && !isAdmin && !await StoreAccess.HasPolicyAsync(db, actor, AppPolicies.ManageServicing, ct))
            {
                throw new UnauthorizedAccessException("Only authorized administrators can edit servicing entries.");
            }
            if (entry != null && entry.TechnicianId != technician.Id)
            {
                throw new ValidationException("A servicing entry cannot be reassigned to another technician. Void it and record a new entry.");
            }
            if (entry == null && technician.IsArchived)
            {
                throw new ValidationException("Choose an active technician.");
            }
            var activeDate = entry?.Date ?? (input.Date != default ? input.Date : today);
            var effectiveAt = entry?.DepositedAt ?? (activeDate == today
                ? DateTimeOffset.UtcNow : AccountingCalendar.At(activeDate, configuration));
            if (input.IsBackdate && input.TransactionTime.HasValue)
            {
                var requestedAt = input.TransactionTime.Value.ToUniversalTime();
                var requestedDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(requestedAt, AccountingCalendar.Zone(configuration)).DateTime);
                if (entry != null && requestedDate != entry.Date)
                {
                    throw new ValidationException("A servicing entry's date cannot be changed here. Void it and record a new entry on the correct date.");
                }
                if (entry == null)
                {
                    activeDate = requestedDate;
                    effectiveAt = requestedAt;
                }
            }
            // A technician can move stores later; existing work belongs to its original store.
            var locationId = entry?.LocationId ?? (technician.LocationId > 0 ? technician.LocationId : input.LocationId);
            if (!await db.StockLocations.AnyAsync(l => l.Id == locationId && l.CanSell && !l.IsDeleted, ct))
            {
                throw new ValidationException("Choose an active selling location for the technician.");
            }
            await AccountingCalendar.EnsureOpenAsync(db, activeDate, ct, locationId: locationId);
            entry ??= await db.MobileServicingEntries.Include(e => e.CashMovement)
                .OrderBy(e => e.Id).FirstOrDefaultAsync(e => e.Date == activeDate && e.LocationId == locationId
                    && e.TechnicianId == technician.Id && !e.IsVoided, ct);
            if (entry == null)
            {
                entry = new MobileServicingEntry
                {
                    RequestId = Guid.NewGuid(), Date = activeDate, LocationId = locationId,
                    TechnicianId = technician.Id, CreatedByUserId = actorId, CreatedAt = effectiveAt
                };
                db.MobileServicingEntries.Add(entry);
            }
            var profit = input.TotalAmount - input.TotalCost;
            var techCut = Math.Round(profit * (input.CommissionRate / 100m), 2, MidpointRounding.AwayFromZero);
            var shopProfit = profit - techCut;
            await UpdateServicingCashAsync(db, entry, shopProfit, actorId, effectiveAt, technician.Name, ct);
            entry.TotalAmount = input.TotalAmount;
            entry.TotalCost = input.TotalCost;
            entry.CommissionRate = input.CommissionRate;
            entry.TechnicianCut = techCut;
            entry.ShopProfit = shopProfit;
            entry.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            entry.UpdatedByUserId = actorId;

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            if (cache is not null)
            {
                await cache.RemoveByTagAsync("monthly-forecast", ct);
            }
            return entry.Id;
        }, ct);
    }

    private static async Task UpdateServicingCashAsync(AppDbContext db, MobileServicingEntry entry,
        decimal newProfit, int actorId, DateTimeOffset effectiveAt, string technician, CancellationToken ct)
    {
        if (entry.CashMovement != null)
        {
            var movement = entry.CashMovement;
            var drawer = await db.CashDrawers.SingleAsync(d => d.Id == movement.CashDrawerId, ct);
            var oldContribution = entry.IsDeposited ? entry.ShopProfit : 0m;
            CashDrawerService.Adjust(db, drawer, movement, movement.Amount + newProfit - oldContribution, actorId);
        }
        else if (newProfit > 0)
        {
            var drawer = await CashDrawerService.RequireDrawerAsync(db, actorId, ct, entry.LocationId);
            var movement = new CashMovement
            {
                RequestId = Guid.NewGuid(), CashDrawerId = drawer.Id, Kind = CashMovementKind.ServicingProfit,
                Amount = newProfit, OccurredAt = entry.DepositedAt ?? effectiveAt, CreatedByUserId = actorId,
                Notes = $"Mobile servicing profit for {entry.Date:yyyy-MM-dd} (Technician: {technician})"
            };
            CashDrawerService.Append(db, drawer, movement);
            entry.CashMovement = movement;
        }
        entry.IsDeposited = true;
        entry.DepositedAt ??= effectiveAt;
    }

    public async Task<BatchMobileServicingResult> SaveBatchMobileServicingAsync(
        ClaimsPrincipal actor,
        BatchMobileServicingInput batch,
        CancellationToken ct = default)
    {
        if (batch.Rows == null || batch.Rows.Count == 0)
        {
            throw new ValidationException("Add at least one technician entry to save.");
        }

        var validRows = batch.Rows.Where(r => r.TechnicianId > 0 && r.TotalAmount > 0).ToList();
        if (validRows.Count == 0)
        {
            throw new ValidationException("Enter a positive servicing amount for at least one technician.");
        }

        if (validRows.Select(r => r.TechnicianId).Distinct().Count() != validRows.Count)
        {
            throw new ValidationException("Duplicate technician found in batch. Combine entries for the same technician into one row.");
        }

        int saved = 0;
        decimal totalServicing = 0;
        decimal totalShopProfit = 0;

        foreach (var row in validRows)
        {
            row.Date = batch.Date;
            row.LocationId = row.LocationId > 0 ? row.LocationId : batch.LocationId;
            row.IsBackdate = batch.IsBackdate;
            row.TransactionTime = batch.TransactionTime;

            await SaveMobileServicingEntryAsync(actor, row, ct);
            saved++;
            totalServicing += row.TotalAmount;
            totalShopProfit += row.ShopProfit;
        }

        return new BatchMobileServicingResult(saved, totalServicing, totalShopProfit);
    }

    public async Task DeleteMobileServicingEntryAsync(ClaimsPrincipal actor, int entryId, CancellationToken ct = default)
    {
        await StoreOperation.RunAsync(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var actorId = await StoreAccess.RequireAsync(db, actor, AppPolicies.ManageServicing, ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var entry = await db.MobileServicingEntries
                .Include(e => e.CashMovement)
                .FirstOrDefaultAsync(e => e.Id == entryId, ct)
                ?? throw new ValidationException("Servicing entry not found.");

            if (entry.IsVoided)
            {
                throw new ValidationException("Cannot delete a voided servicing entry.");
            }

            await AccountingCalendar.EnsureOpenAsync(db, entry.Date, ct, locationId: entry.LocationId);
            await UpdateServicingCashAsync(db, entry, 0m, actorId,
                entry.DepositedAt ?? AccountingCalendar.At(entry.Date, configuration), "Deleted entry", ct);
            // Keep a combined legacy deposit linked to the other entries.
            if (entry.CashMovement is { Amount: 0m } movement
                && !await db.MobileServicingEntries.AnyAsync(e => e.Id != entry.Id && e.CashMovementId == movement.Id, ct))
            {
                entry.CashMovement = null;
                db.CashMovements.Remove(movement);
            }

            db.MobileServicingEntries.Remove(entry);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            if (cache is not null)
            {
                await cache.RemoveByTagAsync("monthly-forecast", ct);
            }
        }, ct);
    }

    public async Task VoidMobileServicingEntryAsync(ClaimsPrincipal actor, int entryId, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ValidationException("A reason is required to void a servicing entry.");
        }

        await StoreOperation.RunAsync(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var actorId = await StoreAccess.RequireAsync(db, actor, AppPolicies.ManageServicing, ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var entry = await db.MobileServicingEntries.Include(e => e.CashMovement).FirstOrDefaultAsync(e => e.Id == entryId, ct)
                ?? throw new ValidationException("Servicing entry not found.");

            if (entry.IsVoided)
            {
                return;
            }

            await AccountingCalendar.EnsureOpenAsync(db, entry.Date, ct, locationId: entry.LocationId);

            var now = DateTimeOffset.UtcNow;
            if (entry.IsDeposited && entry.ShopProfit > 0)
            {
                var drawer = entry.CashMovement?.CashDrawerId is int drawerId
                    ? await db.CashDrawers.SingleAsync(d => d.Id == drawerId, ct)
                    : await CashDrawerService.RequireDrawerAsync(db, actorId, ct, entry.LocationId);
                var movement = new CashMovement
                {
                    RequestId = Guid.NewGuid(),
                    CashDrawerId = drawer.Id,
                    Kind = CashMovementKind.Reversal,
                    Amount = -entry.ShopProfit,
                    Notes = $"Void servicing #{entry.Id} profit: {reason.Trim()}",
                    OccurredAt = entry.CashMovement?.OccurredAt ?? entry.DepositedAt ?? AccountingCalendar.At(entry.Date, configuration),
                    CreatedByUserId = actorId
                };
                CashDrawerService.Append(db, drawer, movement);
            }

            entry.IsVoided = true;
            entry.VoidedAt = now;
            entry.VoidedByUserId = actorId;
            entry.VoidReason = reason.Trim();
            entry.UpdatedAt = now;
            entry.UpdatedByUserId = actorId;

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            if (cache is not null)
            {
                await cache.RemoveByTagAsync("monthly-forecast", ct);
            }
        }, ct);
    }

    public async Task<(decimal DepositedAmount, int EntriesCount)> DepositServicingProfitAsync(
        ClaimsPrincipal actor,
        DateOnly date,
        int locationId,
        CancellationToken ct = default)
    {
        return await StoreOperation.RunAsync<(decimal DepositedAmount, int EntriesCount)>(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var actorId = await StoreAccess.RequireAsync(db, actor, AppRoles.SalesAssociate, ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var query = db.MobileServicingEntries
                .Where(e => e.LocationId == locationId && !e.IsDeposited && !e.IsVoided);

            List<MobileServicingEntry> undepositedEntries;
            if (date != default)
            {
                undepositedEntries = await query.Where(e => e.Date == date).ToListAsync(ct);
            }
            else
            {
                undepositedEntries = await query.ToListAsync(ct);
            }

            if (undepositedEntries.Count == 0)
            {
                throw new ValidationException("No undeposited servicing profit found for this date and location.");
            }

            foreach (var entryDate in undepositedEntries.Select(e => e.Date).Distinct())
            {
                await AccountingCalendar.EnsureOpenAsync(db, entryDate, ct, locationId: locationId);
            }
            decimal totalDeposited = 0m;
            foreach (var entry in undepositedEntries)
            {
                var depositTime = AccountingCalendar.At(entry.Date, configuration);
                await UpdateServicingCashAsync(db, entry, entry.ShopProfit, actorId, depositTime, "Historical servicing", ct);
                entry.UpdatedByUserId = actorId;
                entry.UpdatedAt = DateTimeOffset.UtcNow;
                totalDeposited += entry.ShopProfit;
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return (totalDeposited, undepositedEntries.Count);
        }, ct);
    }

    public async Task<decimal> GetUndepositedServicingProfitAsync(DateOnly date, int locationId, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var query = db.MobileServicingEntries
            .Where(e => e.LocationId == locationId && !e.IsDeposited && !e.IsVoided);

        if (date != default)
        {
            query = query.Where(e => e.Date == date);
        }

        return await query.SumAsync(e => (decimal?)e.ShopProfit, ct) ?? 0m;
    }

    public async Task<ServicingReportData> GetServicingReportAsync(
        ClaimsPrincipal actor,
        DateOnly startDate,
        DateOnly endDate,
        int? locationId = null,
        int? technicianId = null,
        string? search = null,
        CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await StoreAccess.RequireAsync(db, actor, AppRoles.SalesAssociate, ct);

        var locations = await GetLocationsAsync(ct);
        var technicians = await GetTechniciansAsync(includeArchived: true, ct: ct);

        var query = db.MobileServicingEntries.AsNoTracking()
            .Include(e => e.Technician)
            .Include(e => e.Location)
            .Where(e => e.Date >= startDate && e.Date <= endDate && !e.IsVoided);

        if (locationId.HasValue && locationId.Value > 0)
        {
            query = query.Where(e => e.LocationId == locationId.Value);
        }

        if (technicianId.HasValue && technicianId.Value > 0)
        {
            query = query.Where(e => e.TechnicianId == technicianId.Value);
        }

        foreach (var token in ReportSearch.Parse(search))
        {
            var term = token.Value.ToLowerInvariant();
            var entryId = ReportSearch.TryParseId(token.Value);
            query = token.Field switch
            {
                "id" => query.Where(e => e.Id == entryId),
                "technician" or "party" => query.Where(e => e.Technician != null && e.Technician.Name.ToLower().Contains(term)),
                "location" => query.Where(e => e.Location != null && e.Location.Name.ToLower().Contains(term)),
                "notes" => query.Where(e => e.Notes != null && e.Notes.ToLower().Contains(term)),
                _ => query.Where(e => e.Id == entryId
                    || (e.Technician != null && e.Technician.Name.ToLower().Contains(term))
                    || (e.Location != null && e.Location.Name.ToLower().Contains(term))
                    || (e.Notes != null && e.Notes.ToLower().Contains(term)))
            };
        }

        var entriesList = await query
            .OrderByDescending(e => e.Date)
            .ThenBy(e => e.Technician!.Name)
            .ToArrayAsync(ct);

        var entryDtos = entriesList.Select(e => new MobileServicingEntryDto(
            e.Id,
            e.Date,
            e.LocationId,
            e.Location?.Name ?? "Store",
            e.TechnicianId,
            e.Technician?.Name ?? "Technician",
            e.TotalAmount,
            e.TotalCost,
            e.CommissionRate,
            Math.Max(0m, e.TotalAmount - e.TotalCost),
            e.TechnicianCut,
            e.ShopProfit,
            e.IsDeposited,
            e.DepositedAt,
            e.CreatedAt,
            e.Notes,
            e.IsVoided
        )).ToArray();

        var techSummaries = entriesList
            .GroupBy(e => e.TechnicianId)
            .Select(g =>
            {
                var first = g.First();
                return new ServicingReportTechnicianRow(
                    first.TechnicianId,
                    first.Technician?.Name ?? "Technician",
                    first.Location?.Name ?? "Store",
                    first.CommissionRate,
                    g.Select(e => e.Date).Distinct().Count(),
                    g.Sum(e => e.TotalAmount),
                    g.Sum(e => e.TotalCost),
                    g.Sum(e => Math.Max(0m, e.TotalAmount - e.TotalCost)),
                    g.Sum(e => e.TechnicianCut),
                    g.Sum(e => e.ShopProfit)
                );
            })
            .OrderBy(t => t.TechnicianName)
            .ToArray();

        var summary = new MobileServicingSummaryDto(
            TechnicianCount: entriesList.Select(e => e.TechnicianId).Distinct().Count(),
            TotalServicingAmount: entriesList.Sum(e => e.TotalAmount),
            TotalCost: entriesList.Sum(e => e.TotalCost),
            TotalProfit: entriesList.Sum(e => Math.Max(0m, e.TotalAmount - e.TotalCost)),
            TotalTechnicianCut: entriesList.Sum(e => e.TechnicianCut),
            TotalShopProfit: entriesList.Sum(e => e.ShopProfit),
            UndepositedShopProfit: entriesList.Where(e => !e.IsDeposited).Sum(e => e.ShopProfit),
            DepositedShopProfit: entriesList.Where(e => e.IsDeposited).Sum(e => e.ShopProfit)
        );

        return new ServicingReportData(
            startDate,
            endDate,
            locationId,
            technicianId,
            search,
            summary,
            locations,
            technicians,
            techSummaries,
            entryDtos
        );
    }
}
