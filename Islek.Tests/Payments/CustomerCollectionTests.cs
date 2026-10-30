using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Parties;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Finance;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Payments;
public sealed class CustomerCollectionTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Day = new(2026,10,26);
    private sealed record SeedData(SeededTenant Tenant,Guid Customer,Guid Sale1,Guid Sale2,Guid Opening,Guid Cash);
    private async Task<SeedData> Seed()
    {
        var seed=await database.SeedTenantAsync(withFinancialAccounts:true); await using var db=database.Context(seed.TenantId);
        var party=(await db.Parties.SingleAsync()).Id;
        var opening=(await new PartyOpeningService(db,TimeProvider.System).PostAsync(party,Guid.NewGuid(),seed.UserId,new(PartyBalanceSide.Customer,500,Day.AddDays(-5),0,"Devir")))!.Value.Entry;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(),seed.UserId,new(party,Day.AddDays(-2),null,[new(seed.ProductId,10,12,20,PriceMode.TaxInclusive)]));
        async Task<Guid> Sale() => (await new SaleService(db).PostAsync(Guid.NewGuid(),seed.UserId,new(party,Day.AddDays(-1),null,[new(seed.ProductId,1,120,20,PriceMode.TaxInclusive)]))).Sale.Id;
        return new(seed,party,await Sale(),await Sale(),opening.Id,TestFinancialAccounts.Id(seed.TenantId,PaymentMethod.Cash));
    }
    private static ReceiveCustomerCollection Input(SeedData s) => new(s.Cash,300,PaymentMethod.Cash,Day,[new(CollectionTarget.Opening,s.Opening,200),new(CollectionTarget.Sale,s.Sale1,100)],"Tek ödeme");

    [PostgresFact]
    public async Task One_collection_posts_one_account_and_party_movement_and_sale_and_opening_settle_without_double_counting()
    {
        var seed=await Seed(); await using var db=database.Context(seed.Tenant.TenantId); var service=new CustomerCollectionService(db); var key=Guid.NewGuid();
        var open=(await service.OpenAsync(seed.Customer,limit:1))!; Assert.Equal(3,open.TotalCount); Assert.Equal(740,open.TotalAmount); Assert.True(open.HasMore); Assert.Equal(CollectionTarget.Opening,Assert.Single(open.Entries).Kind);
        var stock=await db.StockMovements.SumAsync(x=>x.Quantity); var result=(await service.PostAsync(seed.Customer,key,seed.Tenant.UserId,Input(seed)))!.Value; Assert.False(result.Replayed);
        var receipt=(await service.GetAsync(seed.Customer,key))!; Assert.Equal(300,receipt.Collection.Amount); Assert.Equal(2,receipt.Allocations.Count);
        var payment=Assert.Single(await db.SalePayments.ToListAsync()); Assert.Equal(key,payment.CollectionId); Assert.Equal(100,payment.Amount);
        Assert.Single(await db.AccountMovements.Where(x=>x.CollectionId==key).ToListAsync()); Assert.Empty(await db.AccountMovements.Where(x=>x.PaymentId==payment.Id).ToListAsync());
        Assert.Single(await db.PartyMovements.Where(x=>x.CollectionId==key).ToListAsync()); Assert.Empty(await db.PartyMovements.Where(x=>x.PaymentId==payment.Id).ToListAsync());
        Assert.Equal(10300,await db.AccountMovements.Where(x=>x.AccountId==seed.Cash).SumAsync(x=>x.Amount));
        Assert.Equal(20,(await SaleSettlementQuery.Read(db,[seed.Sale1]).SingleAsync()).RemainingAmount);
        Assert.Equal(440,(await service.OpenAsync(seed.Customer))!.TotalAmount); Assert.Equal(300,(await service.OpenAsync(seed.Customer))!.Entries.Single(x=>x.Kind==CollectionTarget.Opening).RemainingAmount);
        var statement=(await new PartyStatementQuery(db).ReadAsync(seed.Customer))!; Assert.Single(statement.Entries,x=>x.Type==StatementEntryType.CustomerCollection); Assert.DoesNotContain(statement.Entries,x=>x.Type==StatementEntryType.Payment);
        Assert.Equal(100,(await new CustomerSaleSummaryQuery(db).ReadAsync(seed.Sale1))!.PaidAmount);
        var cash=(await new CashCountService(db,TimeProvider.System).PreviewAsync(seed.Cash,Day))!; Assert.Equal(300,cash.Inflow); Assert.Equal(seed.Tenant.UserId,Assert.Single(cash.Activity).UserId);
        Assert.True((await service.PostAsync(seed.Customer,key,seed.Tenant.UserId,Input(seed) with { Allocations=Input(seed).Allocations.Reverse().ToArray() }))!.Value.Replayed);
        Assert.Equal(stock,await db.StockMovements.SumAsync(x=>x.Quantity));
        var sale=await db.Sales.Include(x=>x.Lines).SingleAsync(x=>x.Id==seed.Sale1);
        await new SaleReturnService(db).PostAsync(sale.Id,Guid.NewGuid(),seed.Tenant.UserId,new(Day,"İade",[new(sale.Lines[0].Id,1)]));
        Assert.Equal(100,(await SaleSettlementQuery.Read(db,[sale.Id]).SingleAsync()).RefundDueAmount);
        await new SaleRefundService(db).PostAsync(sale.Id,Guid.NewGuid(),seed.Tenant.UserId,new(100,PaymentMethod.Cash,Day,AccountId:seed.Cash));
        Assert.Equal(0,(await SaleSettlementQuery.Read(db,[sale.Id]).SingleAsync()).RefundDueAmount); Assert.Equal(10200,await db.AccountMovements.Where(x=>x.AccountId==seed.Cash).SumAsync(x=>x.Amount));
    }
    [PostgresFact]
    public async Task Invalid_or_cross_customer_items_amounts_accounts_and_dates_roll_back_the_complete_command()
    {
        var s=await Seed(); var other=await Seed();
        var bad=new[] {
            Input(s) with { Amount=299 }, Input(s) with { Amount=0 }, Input(s) with { Allocations=[] },
            Input(s) with { Amount=400,Allocations=[new(CollectionTarget.Opening,s.Opening,200),new(CollectionTarget.Opening,s.Opening,200)] },
            Input(s) with { Allocations=[new(CollectionTarget.Opening,s.Opening,179),new(CollectionTarget.Sale,s.Sale1,121)] },
            Input(s) with { Allocations=[new(CollectionTarget.Opening,s.Opening,200),new(CollectionTarget.Sale,other.Sale1,100)] },
            Input(s) with { Allocations=[new(CollectionTarget.Opening,other.Opening,200),new(CollectionTarget.Sale,s.Sale1,100)] },
            Input(s) with { Allocations=[new(CollectionTarget.Opening,s.Opening,200),new((CollectionTarget)99,s.Sale1,100)] },
            Input(s) with { AccountId=other.Cash }, Input(s) with { Method=PaymentMethod.Card }, Input(s) with { OperationDate=Day.AddDays(-2) },
            Input(s) with { Amount=300.001m }, Input(s) with { Reference=new string('x',201) }
        };
        foreach(var body in bad) {
            await using var db=database.Context(s.Tenant.TenantId);
            await Assert.ThrowsAnyAsync<Exception>(()=>new CustomerCollectionService(db).PostAsync(s.Customer,Guid.NewGuid(),s.Tenant.UserId,body));
            await using var check=database.Context(s.Tenant.TenantId); Assert.Empty(await check.CustomerCollections.ToListAsync()); Assert.Empty(await check.CollectionAllocations.ToListAsync()); Assert.Empty(await check.SalePayments.ToListAsync()); Assert.Empty(await check.CollectionOutbox.ToListAsync());
            Assert.Equal(10000,await check.AccountMovements.Where(x=>x.AccountId==s.Cash).SumAsync(x=>x.Amount));
        }
        await using var context=database.Context(s.Tenant.TenantId); var customer=new Party(Guid.NewGuid(),s.Tenant.TenantId,"OTHER","Başka müşteri",true,false); context.Parties.Add(customer); await context.SaveChangesAsync();
        await Assert.ThrowsAsync<CollectionChangedException>(()=>new CustomerCollectionService(context).PostAsync(customer.Id,Guid.NewGuid(),s.Tenant.UserId,Input(s)));
    }
    [PostgresFact]
    public async Task Opening_corrections_cannot_reduce_collected_amount_and_supplier_or_negative_opening_is_not_collected()
    {
        var s=await Seed(); await using var db=database.Context(s.Tenant.TenantId); var service=new CustomerCollectionService(db);
        await service.PostAsync(s.Customer,Guid.NewGuid(),s.Tenant.UserId,new(s.Cash,200,PaymentMethod.Cash,Day,[new(CollectionTarget.Opening,s.Opening,200)]));
        var openings=new PartyOpeningService(db,TimeProvider.System);
        await Assert.ThrowsAsync<ArgumentException>(()=>openings.PostAsync(s.Customer,Guid.NewGuid(),s.Tenant.UserId,new(PartyBalanceSide.Customer,199,Day.AddDays(-5),1,"Düzeltme")));
        await openings.PostAsync(s.Customer,Guid.NewGuid(),s.Tenant.UserId,new(PartyBalanceSide.Customer,200,Day.AddDays(-5),1,"Düzeltme"));
        Assert.DoesNotContain((await service.OpenAsync(s.Customer))!.Entries,x=>x.Kind==CollectionTarget.Opening);
        var supplier=(await openings.PostAsync(s.Customer,Guid.NewGuid(),s.Tenant.UserId,new(PartyBalanceSide.Supplier,500,Day.AddDays(-5),0,"Tedarikçi borcu")))!.Value.Entry;
        await Assert.ThrowsAsync<CollectionChangedException>(()=>service.PostAsync(s.Customer,Guid.NewGuid(),s.Tenant.UserId,new(s.Cash,100,PaymentMethod.Cash,Day,[new(CollectionTarget.Opening,supplier.Id,100)])));
        Assert.Equal(500,(await openings.ReadAsync(s.Customer))!.Supplier!.Balance);
    }
    [PostgresFact]
    public async Task Concurrent_duplicate_is_once_and_competing_collection_and_direct_payment_cannot_overcollect()
    {
        var s=await Seed(); var key=Guid.NewGuid();
        async Task<bool> Post(Guid id,ReceiveCustomerCollection body) { await using var db=database.Context(s.Tenant.TenantId); return (await new CustomerCollectionService(db).PostAsync(s.Customer,id,s.Tenant.UserId,body))!.Value.Replayed; }
        Assert.Single(await Task.WhenAll(Post(key,Input(s)),Post(key,Input(s))),x=>x);
        await Assert.ThrowsAsync<CollectionConflictException>(()=>Post(key,Input(s) with { Reference="Farklı" }));
        var body=new ReceiveCustomerCollection(s.Cash,120,PaymentMethod.Cash,Day,[new(CollectionTarget.Sale,s.Sale2,120)]);
        async Task<bool> Bulk() { try { await Post(Guid.NewGuid(),body); return true; } catch(CollectionChangedException) { return false; } }
        async Task<bool> Direct() { await using var db=database.Context(s.Tenant.TenantId); try { await new SalePaymentService(db).PostAsync(s.Sale2,Guid.NewGuid(),s.Tenant.UserId,new(120,PaymentMethod.Cash,Day,AccountId:s.Cash)); return true; } catch(PaymentExceedsRemainingException) { return false; } }
        Assert.Single(await Task.WhenAll(Bulk(),Direct()),x=>x);
        await using var check=database.Context(s.Tenant.TenantId); Assert.Equal(120,await check.SalePayments.Where(x=>x.SaleId==s.Sale2).SumAsync(x=>x.Amount)); Assert.Equal(10420,await check.AccountMovements.Where(x=>x.AccountId==s.Cash).SumAsync(x=>x.Amount));
    }
    [PostgresFact]
    public async Task Late_outbox_failure_rolls_back_parent_both_children_allocations_and_ledgers_and_retry_is_clean()
    {
        var s=await Seed(); var key=Guid.NewGuid(); var input=new ReceiveCustomerCollection(s.Cash,340,PaymentMethod.Cash,Day,[new(CollectionTarget.Sale,s.Sale1,120),new(CollectionTarget.Sale,s.Sale2,120),new(CollectionTarget.Opening,s.Opening,100)]);
        await using var admin=database.Context(s.Tenant.TenantId,admin:true);
        await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_collection() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_collection BEFORE INSERT ON islek.collection_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_collection();");
        try {
            await using var db=database.Context(s.Tenant.TenantId); await Assert.ThrowsAsync<DbUpdateException>(()=>new CustomerCollectionService(db).PostAsync(s.Customer,key,s.Tenant.UserId,input));
            await using var check=database.Context(s.Tenant.TenantId); Assert.Empty(await check.CustomerCollections.ToListAsync()); Assert.Empty(await check.SalePayments.ToListAsync()); Assert.Empty(await check.PaymentOutbox.ToListAsync()); Assert.Empty(await check.CollectionAllocations.ToListAsync()); Assert.Empty(await check.CollectionOutbox.ToListAsync());
            Assert.Equal(10000,await check.AccountMovements.Where(x=>x.AccountId==s.Cash).SumAsync(x=>x.Amount)); Assert.Empty(await check.PartyMovements.Where(x=>x.CollectionId!=null).ToListAsync());
        } finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_collection ON islek.collection_outbox; DROP FUNCTION islek.fail_collection();"); }
        await using var retry=database.Context(s.Tenant.TenantId); await new CustomerCollectionService(retry).PostAsync(s.Customer,key,s.Tenant.UserId,input);
        Assert.Equal(1,(await retry.CustomerCollections.SingleAsync()).Sequence); Assert.Equal(new[]{1,2},await retry.SalePayments.OrderBy(x=>x.Sequence).Select(x=>x.Sequence).ToArrayAsync());
    }
    [PostgresFact]
    public async Task Posted_documents_are_immutable_and_rls_hides_every_collection_table()
    {
        var s=await Seed(); var other=await Seed(); await using var db=database.Context(s.Tenant.TenantId);
        await new CustomerCollectionService(db).PostAsync(s.Customer,Guid.NewGuid(),s.Tenant.UserId,Input(s));
        db.ChangeTracker.Clear(); db.Remove(await db.CollectionAllocations.FirstAsync()); await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlRawAsync("DELETE FROM islek.customer_collections"));
        await using var foreign=database.Context(other.Tenant.TenantId); Assert.Empty(await foreign.CustomerCollections.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.CollectionAllocations.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.CollectionOutbox.IgnoreQueryFilters().ToListAsync());
        await using var none=database.Context(null); Assert.Empty(await none.CustomerCollections.IgnoreQueryFilters().ToListAsync());
    }
    [PostgresFact]
    public async Task Api_owner_only_contract_csrf_account_and_customer_boundaries_apply_and_response_has_no_hash_or_cost()
    {
        using var app=new ApiHarness(database); using var owner=app.Client(); using var cashier=app.Client(); using var anon=app.Client();
        await ApiHarness.RegisterAsync(owner); var uid=await ApiHarness.RegisterAsync(cashier); var tenant=await ApiHarness.CreateTenantAsync(owner); var mid=await ApiHarness.AddEmployeeAsync(owner,tenant,uid);
        await using(var db=database.Context(tenant)) { var member=await db.Memberships.SingleAsync(x=>x.Id==mid); member.ConfigureSalesAccess(MembershipRole.Cashier,true,true,false,false,false,0); await db.SaveChangesAsync(); }
        var root=$"/api/v1/tenants/{tenant}";
        using var partyResponse=await ApiHarness.SendAsync(owner,HttpMethod.Post,root+"/parties",new {code="COLLECT",name="Müşteri",isCustomer=true,isSupplier=true}); await ApiHarness.StatusAsync(partyResponse,HttpStatusCode.Created);
        var party=(await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); var cash=await TestFinancialAccounts.EnsureApiAsync(owner,tenant,"Cash");
        using var openingResponse=await ApiHarness.SendAsync(owner,HttpMethod.Post,root+$"/parties/{party}/opening-balances",new {side="Customer",balance=500,operationDate="2026-10-21",expectedRevision=0,reason="Devir"},Guid.NewGuid()); await ApiHarness.StatusAsync(openingResponse,HttpStatusCode.Created);
        var opening=(await openingResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); var path=root+$"/parties/{party}/collections";
        var body=new {accountId=cash,amount=100,method="Cash",operationDate="2026-10-26",allocations=new[]{new{kind="Opening",id=opening,amount=100}}}; var key=Guid.NewGuid();
        using var unauth=await anon.GetAsync(path+"/open-items"); await ApiHarness.StatusAsync(unauth,HttpStatusCode.Unauthorized);
        using var denied=await ApiHarness.SendAsync(cashier,HttpMethod.Post,path,body,key); await ApiHarness.StatusAsync(denied,HttpStatusCode.Forbidden);
        using var deniedRead=await cashier.GetAsync(path+"/open-items"); await ApiHarness.StatusAsync(deniedRead,HttpStatusCode.Forbidden);
        using var noCsrf=await owner.PostAsJsonAsync(path,body); await ApiHarness.StatusAsync(noCsrf,HttpStatusCode.BadRequest);
        using var noKey=await ApiHarness.SendAsync(owner,HttpMethod.Post,path,body); await ApiHarness.StatusAsync(noKey,HttpStatusCode.BadRequest);
        using var response=await ApiHarness.SendAsync(owner,HttpMethod.Post,path,body,key); await ApiHarness.StatusAsync(response,HttpStatusCode.Created);
        var json=await response.Content.ReadAsStringAsync(); Assert.DoesNotContain("requestHash",json); Assert.DoesNotContain("cost",json.ToLowerInvariant());
        using var replay=await ApiHarness.SendAsync(owner,HttpMethod.Post,path,body,key); await ApiHarness.StatusAsync(replay,HttpStatusCode.OK);
        var items=await owner.GetFromJsonAsync<JsonElement>(path+"/open-items"); Assert.Equal(400,items.GetProperty("totalAmount").GetDecimal());
        var history=await owner.GetFromJsonAsync<JsonElement>(path); Assert.Equal(1,history.GetProperty("totalCount").GetInt32());
        var balance=await owner.GetFromJsonAsync<JsonElement>(root+"/sales/customer-balances"); Assert.Equal(400,balance[0].GetProperty("receivable").GetDecimal());
        var another=await ApiHarness.CreateTenantAsync(owner); using var hidden=await owner.GetAsync($"/api/v1/tenants/{another}/parties/{party}/collections/{key}"); await ApiHarness.StatusAsync(hidden,HttpStatusCode.NotFound);
    }
}
