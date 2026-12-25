using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Shared.Enums;
using JASIntStoreManagement.Persistence;
using JASIntStoreManagement.Persistence.Entities;
using JASIntStoreManagement.Services;
using JASIntStoreManagement.Tests.Integration.Infrastructure;

namespace JASIntStoreManagement.Tests.Integration.Services;

public class ServicingServiceTests : PosIntegrationTestBase
{
    [Test]
    public async Task SaveMobileServicingEntry_WhenBackdated_AutoDepositsToCashDrawerOnSameDate()
    {
        await using var scope = CreateScope();
        var servicing = scope.ServiceProvider.GetRequiredService<ServicingService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var locId = await inventory.AddLocationAsync(AdminUser, "Servicing Outlet A", canSell: true);
        var tech = new Technician
        {
            Name = "Rahim Tech",
            LocationId = locId,
            DefaultCommissionRate = 50m
        };
        db.Technicians.Add(tech);
        await db.SaveChangesAsync();

        var backdate = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-3);
        var input = new MobileServicingEntryInput
        {
            TechnicianId = tech.Id,
            LocationId = locId,
            TotalAmount = 2000m,
            TotalCost = 500m,
            CommissionRate = 50m,
            IsBackdate = true,
            TransactionTime = backdate,
            Notes = "Backdated screen replacement"
        };

        var entryId = await servicing.SaveMobileServicingEntryAsync(AdminUser, input);
        await entryId.Should().BeGreaterThan(0);

        var entry = await db.MobileServicingEntries
            .Include(e => e.CashMovement)
            .AsNoTracking()
            .SingleAsync(e => e.Id == entryId);

        await entry.IsDeposited.Should().BeTrue();
        await entry.DepositedAt.Should().BeEqualTo(backdate.ToUniversalTime());
        await entry.ShopProfit.Should().BeEqualTo(750m);
        await entry.CashMovementId.HasValue.Should().BeTrue();
        await entry.CashMovement.Should().NotBeNull();
        await entry.CashMovement!.Amount.Should().BeEqualTo(750m);
        await entry.CashMovement.Kind.Should().BeEqualTo(CashMovementKind.ServicingProfit);
        await entry.CashMovement.OccurredAt.Should().BeEqualTo(backdate.ToUniversalTime());
    }

    [Test]
    public async Task DepositServicingProfitAsync_WhenCalledFromDrawer_DepositsPastDateOnEntryDate()
    {
        await using var scope = CreateScope();
        var servicing = scope.ServiceProvider.GetRequiredService<ServicingService>();
        var drawerService = scope.ServiceProvider.GetRequiredService<CashDrawerService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var locId = await inventory.AddLocationAsync(AdminUser, "Servicing Outlet B", canSell: true);
        var tech = new Technician
        {
            Name = "Karim Tech",
            LocationId = locId,
            DefaultCommissionRate = 40m
        };
        db.Technicians.Add(tech);
        await db.SaveChangesAsync();

        var pastDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-4));
        var pastEntry = new MobileServicingEntry
        {
            RequestId = Guid.NewGuid(),
            Date = pastDate,
            LocationId = locId,
            TechnicianId = tech.Id,
            TotalAmount = 1000m,
            TotalCost = 200m,
            CommissionRate = 40m,
            TechnicianCut = 320m,
            ShopProfit = 480m,
            IsDeposited = false
        };
        db.MobileServicingEntries.Add(pastEntry);
        await db.SaveChangesAsync();

        // Depositing from cash drawer (date = default) must succeed and deposit on the past date
        var (depositedAmount, entriesCount) = await servicing.DepositServicingProfitAsync(AdminUser, default, locId);

        await depositedAmount.Should().BeEqualTo(480m);
        await entriesCount.Should().BeEqualTo(1);

        var refreshed = await db.MobileServicingEntries
            .Include(e => e.CashMovement)
            .AsNoTracking()
            .SingleAsync(e => e.Id == pastEntry.Id);

        await refreshed.IsDeposited.Should().BeTrue();
        await refreshed.CashMovementId.HasValue.Should().BeTrue();
        await refreshed.CashMovement!.Amount.Should().BeEqualTo(480m);
        await refreshed.CashMovement.Kind.Should().BeEqualTo(CashMovementKind.ServicingProfit);
        var zone = AccountingCalendar.Zone(scope.ServiceProvider.GetService<IConfiguration>());
        var occurredDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(refreshed.CashMovement.OccurredAt, zone).DateTime);
        await occurredDate.Should().BeEqualTo(pastDate);
    }

    [Test]
    public async Task VoidMobileServicingEntry_BackdatedEntry_ReversesOnSameDate()
    {
        await using var scope = CreateScope();
        var servicing = scope.ServiceProvider.GetRequiredService<ServicingService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var locId = await inventory.AddLocationAsync(AdminUser, "Servicing Outlet C", canSell: true);
        var tech = new Technician
        {
            Name = "Salam Tech",
            LocationId = locId,
            DefaultCommissionRate = 50m
        };
        db.Technicians.Add(tech);
        await db.SaveChangesAsync();

        var backdate = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-2);
        var input = new MobileServicingEntryInput
        {
            TechnicianId = tech.Id,
            LocationId = locId,
            TotalAmount = 1500m,
            TotalCost = 500m,
            CommissionRate = 50m,
            IsBackdate = true,
            TransactionTime = backdate,
            Notes = "Repair to void"
        };

        var entryId = await servicing.SaveMobileServicingEntryAsync(AdminUser, input);
        await servicing.VoidMobileServicingEntryAsync(AdminUser, entryId, "Customer cancelled after pickup");

        var voidedEntry = await db.MobileServicingEntries.AsNoTracking().SingleAsync(e => e.Id == entryId);
        await voidedEntry.IsVoided.Should().BeTrue();
        await voidedEntry.VoidReason.Should().BeEqualTo("Customer cancelled after pickup");

        var reversal = await db.CashMovements.AsNoTracking()
            .Where(m => m.Kind == CashMovementKind.Reversal && m.Amount == -500m)
            .OrderByDescending(m => m.Id)
            .FirstOrDefaultAsync();

        await reversal.Should().NotBeNull();
        await reversal!.Amount.Should().BeEqualTo(-500m);
        await DateOnly.FromDateTime(reversal.OccurredAt.DateTime).Should().BeEqualTo(DateOnly.FromDateTime(backdate.DateTime));
    }

    [Test]
    public async Task SaveMobileServicingEntry_WhenNormal_AutoDepositsToCashDrawer()
    {
        await using var scope = CreateScope();
        var servicing = scope.ServiceProvider.GetRequiredService<ServicingService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var locId = await inventory.AddLocationAsync(AdminUser, "Servicing Outlet Live", canSell: true);
        var tech = new Technician
        {
            Name = "Live Tech",
            LocationId = locId,
            DefaultCommissionRate = 40m
        };
        db.Technicians.Add(tech);
        await db.SaveChangesAsync();

        var input = new MobileServicingEntryInput
        {
            TechnicianId = tech.Id,
            LocationId = locId,
            TotalAmount = 3000m,
            TotalCost = 1000m,
            CommissionRate = 40m,
            IsBackdate = false,
            Notes = "Live display repair"
        };

        var entryId = await servicing.SaveMobileServicingEntryAsync(AdminUser, input);
        await entryId.Should().BeGreaterThan(0);

        var entry = await db.MobileServicingEntries
            .Include(e => e.CashMovement)
            .AsNoTracking()
            .SingleAsync(e => e.Id == entryId);

        // Profit = 2000, tech cut = 800 (40%), shop profit = 1200 (60%)
        await entry.IsDeposited.Should().BeTrue();
        await entry.DepositedAt.HasValue.Should().BeTrue();
        await entry.ShopProfit.Should().BeEqualTo(1200m);
        await entry.CashMovementId.HasValue.Should().BeTrue();
        await entry.CashMovement.Should().NotBeNull();
        await entry.CashMovement!.Amount.Should().BeEqualTo(1200m);
        await entry.CashMovement.Kind.Should().BeEqualTo(CashMovementKind.ServicingProfit);

        var drawer = await db.CashDrawers.AsNoTracking().SingleAsync(d => d.StockLocationId == locId);
        await drawer.CurrentCash.Should().BeEqualTo(1200m);
    }

    [Test]
    public async Task SaveMobileServicingEntry_WhenUpdated_AdjustsCashMovementAndDrawerBalance()
    {
        await using var scope = CreateScope();
        var servicing = scope.ServiceProvider.GetRequiredService<ServicingService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var locId = await inventory.AddLocationAsync(AdminUser, "Servicing Outlet Update", canSell: true);
        var tech = new Technician
        {
            Name = "Update Tech",
            LocationId = locId,
            DefaultCommissionRate = 50m
        };
        db.Technicians.Add(tech);
        await db.SaveChangesAsync();

        var input = new MobileServicingEntryInput
        {
            TechnicianId = tech.Id,
            LocationId = locId,
            TotalAmount = 1000m,
            TotalCost = 200m,
            CommissionRate = 50m,
            IsBackdate = false
        };

        var entryId = await servicing.SaveMobileServicingEntryAsync(AdminUser, input);

        // Profit = 800, tech cut = 400, shop profit = 400
        var drawer = await db.CashDrawers.AsNoTracking().SingleAsync(d => d.StockLocationId == locId);
        await drawer.CurrentCash.Should().BeEqualTo(400m);

        // Now edit/update entry with new higher total
        var updateInput = new MobileServicingEntryInput
        {
            Id = entryId,
            TechnicianId = tech.Id,
            LocationId = locId,
            TotalAmount = 1400m,
            TotalCost = 200m,
            CommissionRate = 50m,
            IsBackdate = false
        };

        await servicing.SaveMobileServicingEntryAsync(AdminUser, updateInput);

        // New Profit = 1200, tech cut = 600, shop profit = 600
        var refreshedEntry = await db.MobileServicingEntries
            .Include(e => e.CashMovement)
            .AsNoTracking()
            .SingleAsync(e => e.Id == entryId);

        await refreshedEntry.ShopProfit.Should().BeEqualTo(600m);
        await refreshedEntry.CashMovement!.Amount.Should().BeEqualTo(600m);

        var refreshedDrawer = await db.CashDrawers.AsNoTracking().SingleAsync(d => d.StockLocationId == locId);
        await refreshedDrawer.CurrentCash.Should().BeEqualTo(600m);
    }

    [Test]
    public async Task DeleteMobileServicingEntry_RemovesEntryAndRestoresDrawerCash()
    {
        await using var scope = CreateScope();
        var servicing = scope.ServiceProvider.GetRequiredService<ServicingService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var locId = await inventory.AddLocationAsync(AdminUser, "Servicing Outlet Delete", canSell: true);
        var tech = new Technician
        {
            Name = "Delete Tech",
            LocationId = locId,
            DefaultCommissionRate = 50m
        };
        db.Technicians.Add(tech);
        await db.SaveChangesAsync();

        var input = new MobileServicingEntryInput
        {
            TechnicianId = tech.Id,
            LocationId = locId,
            TotalAmount = 1000m,
            TotalCost = 200m,
            CommissionRate = 50m,
            IsBackdate = false
        };

        var entryId = await servicing.SaveMobileServicingEntryAsync(AdminUser, input);

        var drawer = await db.CashDrawers.AsNoTracking().SingleAsync(d => d.StockLocationId == locId);
        await drawer.CurrentCash.Should().BeEqualTo(400m);

        // Delete entry
        await servicing.DeleteMobileServicingEntryAsync(AdminUser, entryId);

        var deletedEntry = await db.MobileServicingEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == entryId);
        await deletedEntry.Should().BeNull();

        var refreshedDrawer = await db.CashDrawers.AsNoTracking().SingleAsync(d => d.StockLocationId == locId);
        await refreshedDrawer.CurrentCash.Should().BeEqualTo(0m);
    }

    private async Task<(ServicingService Service, int TechnicianId)> SetupServicingAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var technician = new Technician { Name = "Regression Technician", LocationId = 1, DefaultCommissionRate = 50m };
        db.Technicians.Add(technician);
        await db.SaveChangesAsync();
        return (scope.ServiceProvider.GetRequiredService<ServicingService>(), technician.Id);
    }

    [Test]
    public async Task SaveServicing_ZeroProfitThenDailyUpsert_PostsCashExactlyOnce()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var input = new MobileServicingEntryInput { TechnicianId = technicianId, LocationId = 1, TotalAmount = 100m, TotalCost = 100m, CommissionRate = 50m };
        var id = await service.SaveMobileServicingEntryAsync(AdminUser, input);
        input.TotalAmount = 300m;
        await service.SaveMobileServicingEntryAsync(AdminUser, input);
        await service.SaveMobileServicingEntryAsync(AdminUser, input);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.MobileServicingEntries.Include(e => e.CashMovement).SingleAsync(e => e.Id == id);
        await entry.ShopProfit.Should().BeEqualTo(100m);
        await entry.CashMovement.Should().NotBeNull();
        await entry.CashMovement!.Amount.Should().BeEqualTo(100m);
        await (await db.CashMovements.CountAsync(m => m.Kind == CashMovementKind.ServicingProfit)).Should().BeEqualTo(1);
        await (await db.CashDrawers.SingleAsync(d => d.Id == 1)).CurrentCash.Should().BeEqualTo(100100m);
    }

    [Test]
    public async Task SaveServicing_AfterTechnicianMoves_AdjustsOriginalDrawerAndPreservesDate()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var at = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-2);
        var input = new MobileServicingEntryInput { TechnicianId = technicianId, LocationId = 1, TotalAmount = 200m, CommissionRate = 50m, IsBackdate = true, TransactionTime = at };
        var id = await service.SaveMobileServicingEntryAsync(AdminUser, input);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var newLocation = await inventory.AddLocationAsync(AdminUser, "Moved Technician Store", canSell: true);
        var tech = await db.Technicians.SingleAsync(t => t.Id == technicianId);
        tech.LocationId = newLocation;
        await db.SaveChangesAsync();
        input.Id = id;
        input.IsBackdate = false;
        input.TotalAmount = 400m;
        await service.SaveMobileServicingEntryAsync(AdminUser, input);
        var entry = await db.MobileServicingEntries.AsNoTracking().Include(e => e.CashMovement).SingleAsync(e => e.Id == id);
        await entry.LocationId.Should().BeEqualTo(1);
        await entry.CashMovement!.OccurredAt.Should().BeEqualTo(at.ToUniversalTime());
        await entry.CashMovement.Amount.Should().BeEqualTo(200m);
        await (await db.CashDrawers.AsNoTracking().SingleAsync(d => d.Id == 1)).CurrentCash.Should().BeEqualTo(100200m);
    }

    [Test]
    public async Task SaveServicing_BackdatedClosedDay_IsRejectedWithoutPosting()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var at = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-2);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, AccountingCalendar.Zone(null)).DateTime);
        db.NonTradingDays.Add(new NonTradingDay { MarkedById = 1, Date = date, Reason = "Closed regression day" });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => service.SaveMobileServicingEntryAsync(AdminUser,
            new MobileServicingEntryInput { TechnicianId = technicianId, LocationId = 1, TotalAmount = 200m, IsBackdate = true, TransactionTime = at }));
        await (await db.MobileServicingEntries.CountAsync()).Should().BeEqualTo(0);
        await (await db.CashMovements.CountAsync(m => m.Kind == CashMovementKind.ServicingProfit)).Should().BeEqualTo(0);
    }

    [Test]
    public async Task VoidServicing_OriginalDayClosed_IsRejectedAndKeepsCash()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var at = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-2);
        var id = await service.SaveMobileServicingEntryAsync(AdminUser,
            new MobileServicingEntryInput { TechnicianId = technicianId, LocationId = 1, TotalAmount = 200m, CommissionRate = 50m, IsBackdate = true, TransactionTime = at });
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.MobileServicingEntries.SingleAsync(e => e.Id == id);
        db.NonTradingDays.Add(new NonTradingDay { MarkedById = 1, Date = entry.Date, Reason = "Closed regression day" });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => service.VoidMobileServicingEntryAsync(AdminUser, id, "Correction"));
        await (await db.MobileServicingEntries.AsNoTracking().SingleAsync(e => e.Id == id)).IsVoided.Should().BeFalse();
        await (await db.CashDrawers.AsNoTracking().SingleAsync(d => d.Id == 1)).CurrentCash.Should().BeEqualTo(100100m);
    }

    [Test]
    public async Task Servicing_LegacyCombinedDeposit_EditDeleteAndVoidPreserveOtherContribution()
    {
        var (service, technicianId) = await SetupServicingAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var secondTech = new Technician { Name = "Second regression technician", LocationId = 1 };
        db.Technicians.Add(secondTech);
        await db.SaveChangesAsync();
        var at = PostgresTimestamp(DateTimeOffset.UtcNow);
        var drawer = await db.CashDrawers.SingleAsync(d => d.Id == 1);
        var movement = new CashMovement { CashDrawerId = drawer.Id, Notes = "Legacy combined deposit regression", Amount = 150m, Kind = CashMovementKind.ServicingProfit, OccurredAt = at, RequestId = Guid.NewGuid(), CreatedByUserId = 1 };
        CashDrawerService.Append(db, drawer, movement);
        var first = new MobileServicingEntry { TechnicianId = technicianId, LocationId = 1, Date = AccountingCalendar.Today(null), TotalAmount = 100m, ShopProfit = 50m, TechnicianCut = 50m, CommissionRate = 50m, IsDeposited = true, DepositedAt = at, CashMovement = movement, RequestId = Guid.NewGuid() };
        var second = new MobileServicingEntry { TechnicianId = secondTech.Id, LocationId = 1, Date = first.Date, TotalAmount = 200m, ShopProfit = 100m, TechnicianCut = 100m, CommissionRate = 50m, IsDeposited = true, DepositedAt = at, CashMovement = movement, RequestId = Guid.NewGuid() };
        db.MobileServicingEntries.AddRange(first, second);
        await db.SaveChangesAsync();
        await service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { Id = first.Id, TechnicianId = technicianId, LocationId = 1, TotalAmount = 200m, CommissionRate = 50m });
        await Assert.That((await db.CashMovements.AsNoTracking().SingleAsync(m => m.Id == movement.Id)).Amount).IsEqualTo(200m);
        await service.DeleteMobileServicingEntryAsync(AdminUser, first.Id);
        await Assert.That((await db.CashMovements.AsNoTracking().SingleAsync(m => m.Id == movement.Id)).Amount).IsEqualTo(100m);
        await Assert.That((await db.MobileServicingEntries.AsNoTracking().SingleAsync(e => e.Id == second.Id)).ShopProfit).IsEqualTo(100m);
        await Assert.That((await db.CashDrawers.AsNoTracking().SingleAsync(d => d.Id == 1)).CurrentCash).IsEqualTo(100100m);
        await service.VoidMobileServicingEntryAsync(AdminUser, second.Id, "Regression void");
        await service.VoidMobileServicingEntryAsync(AdminUser, second.Id, "Repeated void");
        await Assert.That((await db.CashDrawers.AsNoTracking().SingleAsync(d => d.Id == 1)).CurrentCash).IsEqualTo(100000m);
        await Assert.That(await db.CashMovements.CountAsync(m => m.Kind == CashMovementKind.Reversal)).IsEqualTo(1);
    }

    [Test]
    public async Task SaveServicing_ExplicitZeroProfitEdit_PostsOnOriginalDate()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var at = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-3);
        var id = await service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { TechnicianId = technicianId, LocationId = 1, TotalAmount = 100m, TotalCost = 100m, IsBackdate = true, TransactionTime = at });
        await service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { Id = id, TechnicianId = technicianId, LocationId = 1, TotalAmount = 300m, TotalCost = 100m, CommissionRate = 50m });
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.MobileServicingEntries.Include(e => e.CashMovement).SingleAsync(e => e.Id == id);
        await Assert.That(entry.CashMovement!.Amount).IsEqualTo(100m);
        await Assert.That(entry.CashMovement.OccurredAt).IsEqualTo(at.ToUniversalTime());
        await Assert.That(entry.Date).IsEqualTo(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, AccountingCalendar.Zone(null)).DateTime));
    }

    [Test]
    public async Task SaveServicing_ChangingExistingTechnicianOrDate_IsRejected()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var id = await service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { TechnicianId = technicianId, LocationId = 1, TotalAmount = 100m });
        await Assert.ThrowsAsync<ValidationException>(() => service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { Id = id, TechnicianId = technicianId, LocationId = 1, TotalAmount = 200m, IsBackdate = true, TransactionTime = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-2) }));
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var other = new Technician { Name = "Other technician", LocationId = 1 };
        db.Technicians.Add(other);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { Id = id, TechnicianId = other.Id, LocationId = 1, TotalAmount = 200m }));
        await Assert.That((await db.MobileServicingEntries.AsNoTracking().SingleAsync(e => e.Id == id)).TotalAmount).IsEqualTo(100m);
    }

    [Test]
    public async Task Servicing_EditDeleteAndDepositOnClosedDay_LeaveRecordsUnchanged()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var at = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-3);
        var id = await service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { TechnicianId = technicianId, LocationId = 1, TotalAmount = 100m, IsBackdate = true, TransactionTime = at });
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.MobileServicingEntries.SingleAsync(e => e.Id == id);
        db.NonTradingDays.Add(new NonTradingDay { MarkedById = 1, Date = entry.Date, Reason = "Closed" });
        var other = new Technician { Name = "Undeposited technician", LocationId = 1 };
        db.Technicians.Add(other);
        db.MobileServicingEntries.Add(new MobileServicingEntry { Technician = other, LocationId = 1, Date = entry.Date, TotalAmount = 200m, ShopProfit = 100m, TechnicianCut = 100m, RequestId = Guid.NewGuid() });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => service.SaveMobileServicingEntryAsync(AdminUser, new MobileServicingEntryInput { Id = id, TechnicianId = technicianId, LocationId = 1, TotalAmount = 200m }));
        await Assert.ThrowsAsync<ValidationException>(() => service.DeleteMobileServicingEntryAsync(AdminUser, id));
        await Assert.ThrowsAsync<ValidationException>(() => service.DepositServicingProfitAsync(AdminUser, entry.Date, 1));
        await Assert.That((await db.MobileServicingEntries.AsNoTracking().SingleAsync(e => e.Id == id)).TotalAmount).IsEqualTo(100m);
        await Assert.That((await db.CashDrawers.AsNoTracking().SingleAsync(d => d.Id == 1)).CurrentCash).IsEqualTo(100050m);
    }

    [Test]
    public async Task SaveServicing_WhenCashierOnToday_SucceedsWithoutAdminRole()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var input = new MobileServicingEntryInput
        {
            TechnicianId = technicianId,
            LocationId = 1,
            TotalAmount = 2500m,
            TotalCost = 500m,
            CommissionRate = 50m,
            IsBackdate = false,
            Notes = "Today's normal repair by cashier"
        };
        var entryId = await service.SaveMobileServicingEntryAsync(InventoryUser, input);
        await entryId.Should().BeGreaterThan(0);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.MobileServicingEntries.Include(e => e.CashMovement).SingleAsync(e => e.Id == entryId);
        await entry.IsDeposited.Should().BeTrue();
        await entry.ShopProfit.Should().BeEqualTo(1000m);
        await entry.Date.Should().BeEqualTo(AccountingCalendar.Today(null));
    }

    [Test]
    public async Task SaveBatchServicing_WhenCashierOnToday_SucceedsWithoutAdminRole()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var batch = new BatchMobileServicingInput
        {
            Date = AccountingCalendar.Today(null),
            LocationId = 1,
            IsBackdate = false,
            TransactionTime = null,
            Rows =
            [
                new MobileServicingEntryInput
                {
                    TechnicianId = technicianId,
                    LocationId = 1,
                    TotalAmount = 3000m,
                    TotalCost = 1000m,
                    CommissionRate = 50m
                }
            ]
        };
        var result = await service.SaveBatchMobileServicingAsync(InventoryUser, batch);
        await result.SavedCount.Should().BeEqualTo(1);
        await result.TotalShopProfit.Should().BeEqualTo(1000m);
    }

    [Test]
    public async Task SaveServicing_WhenCashierAttemptsBackdate_ThrowsUnauthorizedAccessException()
    {
        var (service, technicianId) = await SetupServicingAsync();
        var at = PostgresTimestamp(DateTimeOffset.UtcNow).AddDays(-1);
        var input = new MobileServicingEntryInput
        {
            TechnicianId = technicianId,
            LocationId = 1,
            TotalAmount = 1500m,
            IsBackdate = true,
            TransactionTime = at
        };
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SaveMobileServicingEntryAsync(InventoryUser, input));
    }
}
