using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace Islek.Tests.Sales;

public sealed class CustomerSalesMemoryTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Day = new(2026,10,26);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026,10,26,12,0,0,TimeSpan.Zero); }
    private static CustomerSalesMemoryQuery Query(IslekDbContext db) => new(db,new Clock());
    private async Task<(SeededTenant Seed,Guid Party)> Seed()
    {
        var seed=await database.SeedTenantAsync(withFinancialAccounts:true); await using var db=database.Context(seed.TenantId);
        var party=(await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(),seed.UserId,new(party,Day.AddDays(-10),null,[new(seed.ProductId,50,12,20,PriceMode.TaxInclusive)]));
        return (seed,party);
    }
    [PostgresFact]
    public async Task Last_price_uses_latest_retained_line_and_discounted_unit_prices_and_excludes_future_and_other_customers()
    {
        var (s,party)=await Seed(); await using var db=database.Context(s.TenantId);
        var sales=new SaleService(db);
        await sales.PostAsync(Guid.NewGuid(),s.UserId,new(party,Day.AddDays(-3),null,[new(s.ProductId,2,100,20,PriceMode.TaxInclusive,DiscountKind.Amount,20,"Eski özel neden")]));
        var earlier=(await sales.PostAsync(Guid.NewGuid(),s.UserId,new(party,Day.AddDays(-1),null,[new(s.ProductId,3,120,20,PriceMode.TaxInclusive,DiscountKind.Percentage,10,"Kampanya")]))).Sale;
        var latest=(await sales.PostAsync(Guid.NewGuid(),s.UserId,new(party,Day,null,[new(s.ProductId,1,100,10,PriceMode.TaxExclusive),new(s.ProductId,2,150,20,PriceMode.TaxInclusive,DiscountKind.Amount,30,"Gizli gerekçe")]))).Sale;
        await sales.PostAsync(Guid.NewGuid(),s.UserId,new(party,Day.AddDays(1),null,[new(s.ProductId,1,999,20,PriceMode.TaxInclusive)]));
        var other=new Party(Guid.NewGuid(),s.TenantId,"OTHER","Başka müşteri",true,false); db.Parties.Add(other); await db.SaveChangesAsync();
        await sales.PostAsync(Guid.NewGuid(),s.UserId,new(other.Id,Day,null,[new(s.ProductId,1,999,20,PriceMode.TaxInclusive)]));
        var memory=(await Query(db).LastPriceAsync(party,s.ProductId,s.UserId))!; var price=memory.LastSale!;
        Assert.Equal(Day,memory.AsOfDate); Assert.Equal(latest.Id,price.SaleId); Assert.Equal(2,price.Position); Assert.Equal(150,price.UnitPrice);
        Assert.Equal(135,price.EffectiveUnitPrice); Assert.Equal(112.5m,price.NetUnitPrice); Assert.Equal(135,price.GrossUnitPrice); Assert.Equal(30,price.DiscountAmount);
        var line=latest.Lines.Single(x=>x.Position==2);
        await new SaleReturnService(db).PostAsync(latest.Id,Guid.NewGuid(),s.UserId,new(Day,"Kısmi iade",[new(line.Id,1)]));
        Assert.Equal(135,(await Query(db).LastPriceAsync(party,s.ProductId,s.UserId))!.LastSale!.EffectiveUnitPrice);
        await new SaleReturnService(db).PostAsync(latest.Id,Guid.NewGuid(),s.UserId,new(Day,"Kalan iade",[new(line.Id,1)]));
        Assert.Equal(1,(await Query(db).LastPriceAsync(party,s.ProductId,s.UserId))!.LastSale!.Position);
        await new SaleReturnService(db).PostAsync(latest.Id,Guid.NewGuid(),s.UserId,new(Day,"Diğer satır iadesi",[new(latest.Lines.Single(x=>x.Position==1).Id,1)]));
        var fallback=(await Query(db).LastPriceAsync(party,s.ProductId,s.UserId))!.LastSale!; Assert.Equal(earlier.Id,fallback.SaleId); Assert.Equal(108,fallback.EffectiveUnitPrice);
    }
    [PostgresFact]
    public async Task Operation_date_precedes_record_time_and_effective_price_is_explicitly_rounded_to_four_decimals()
    {
        var (s,party)=await Seed(); await using var db=database.Context(s.TenantId); var sales=new SaleService(db);
        var recent=(await sales.PostAsync(Guid.NewGuid(),s.UserId,new(party,Day,null,[new(s.ProductId,3,100,20,PriceMode.TaxExclusive,DiscountKind.Amount,1,"Yuvarlama")]))).Sale;
        await sales.PostAsync(Guid.NewGuid(),s.UserId,new(party,Day.AddDays(-1),null,[new(s.ProductId,1,900,20,PriceMode.TaxInclusive)]));
        var price=(await Query(db).LastPriceAsync(party,s.ProductId,s.UserId))!.LastSale!;
        Assert.Equal(recent.Id,price.SaleId); Assert.Equal(99.6667m,price.EffectiveUnitPrice); Assert.Equal(119.6m,price.GrossUnitPrice);
        var tied=(await sales.PostAsync(Guid.NewGuid(),s.UserId,new(party,Day,null,[new(s.ProductId,1,75,20,PriceMode.TaxInclusive)]))).Sale;
        Assert.Equal(tied.Id,(await Query(db).LastPriceAsync(party,s.ProductId,s.UserId))!.LastSale!.SaleId);
    }
    [PostgresFact]
    public async Task Repeat_is_read_only_uses_current_cards_and_original_quantities_and_has_no_old_financial_or_private_fields()
    {
        var (s,party)=await Seed(); await using var db=database.Context(s.TenantId);
        var source=(await new SaleService(db).PostAsync(Guid.NewGuid(),s.UserId,new(party,Day.AddDays(-1),"PRIVATE REFERENCE",[new(s.ProductId,2,100,20,PriceMode.TaxInclusive,DiscountKind.Percentage,10,"PRIVATE DISCOUNT")],
            ImmediatePayment:new(TestFinancialAccounts.Id(s.TenantId,PaymentMethod.Cash),PaymentMethod.Cash)))).Sale;
        await new SaleReturnService(db).PostAsync(source.Id,Guid.NewGuid(),s.UserId,new(Day,"İade",[new(source.Lines[0].Id,1)]));
        var product=await db.Products.SingleAsync(); product.Rename("Güncel ad"); product.SetSellingPrice(200,10,PriceMode.TaxExclusive); product.SetActive(false); await db.SaveChangesAsync();
        var before=new[]{await db.Sales.CountAsync(),await db.SalePayments.CountAsync(),await db.StockMovements.CountAsync(),await db.PartyMovements.CountAsync(),await db.AccountMovements.CountAsync(),await db.SaleOutbox.CountAsync(),await db.PaymentOutbox.CountAsync()};
        var template=(await Query(db).RepeatAsync(source.Id,s.UserId))!; Assert.Equal(source.Id,template.SourceSaleId); Assert.True(template.CustomerAvailable);
        var row=Assert.Single(template.Lines); Assert.Equal(2,row.Quantity); Assert.Equal("Telefon kılıfı",row.OriginalName); Assert.Equal("Güncel ad",row.CurrentProduct!.Name); Assert.False(row.CurrentProduct.IsActive);
        Assert.Equal(200,row.CurrentProduct.UnitPrice); Assert.Equal(10,row.CurrentProduct.TaxRate); Assert.Equal(PriceMode.TaxExclusive,row.CurrentProduct.PriceMode); Assert.Equal(49,row.CurrentProduct.StockQuantity);
        var json=JsonSerializer.Serialize(template).ToLowerInvariant(); foreach(var secret in new[]{"private","cost","requesthash","discountreason","accountid","duedate","paidamount"}) Assert.DoesNotContain(secret,json);
        var after=new[]{await db.Sales.CountAsync(),await db.SalePayments.CountAsync(),await db.StockMovements.CountAsync(),await db.PartyMovements.CountAsync(),await db.AccountMovements.CountAsync(),await db.SaleOutbox.CountAsync(),await db.PaymentOutbox.CountAsync()}; Assert.Equal(before,after);
        Assert.Equal(100,(await db.Sales.Include(x=>x.Lines).SingleAsync()).Lines[0].UnitPrice);
    }
    [PostgresFact]
    public async Task Missing_history_is_null_and_general_customer_has_no_personal_price_history_but_can_be_repeated()
    {
        var (s,party)=await Seed(); await using var db=database.Context(s.TenantId);
        Assert.Null((await Query(db).LastPriceAsync(party,s.ProductId,s.UserId))!.LastSale);
        var sale=(await new SaleService(db).PostAsync(Guid.NewGuid(),s.UserId,new(Guid.Empty,Day,null,[new(s.ProductId,1,100,20,PriceMode.TaxInclusive)],UseGeneralCustomer:true,
            ImmediatePayment:new(TestFinancialAccounts.Id(s.TenantId,PaymentMethod.Cash),PaymentMethod.Cash)))).Sale;
        var template=(await Query(db).RepeatAsync(sale.Id,s.UserId))!; Assert.True(template.IsGeneralCustomer); Assert.Equal(1,Assert.Single(template.Lines).Quantity);
        await Assert.ThrowsAsync<ArgumentException>(()=>Query(db).LastPriceAsync(sale.CustomerId,s.ProductId,s.UserId));
    }
    [PostgresFact]
    public async Task Positive_price_that_rounds_to_zero_cannot_be_applied_but_actual_free_line_can()
    {
        var (s,party)=await Seed(); await using var db=database.Context(s.TenantId);
        var product=new Islek.Domain.Catalog.Product(Guid.NewGuid(),s.TenantId,"TINY","Küçük birim",kind:Islek.Domain.Catalog.ProductKind.Service);
        db.Products.Add(product); await db.SaveChangesAsync();
        await new SaleService(db).PostAsync(Guid.NewGuid(),s.UserId,new(party,Day,null,[new(product.Id,1000000,0.0001m,0,PriceMode.TaxExclusive,DiscountKind.Amount,99.99m,"Yuvarlama sınırı")]));
        var price=(await Query(db).LastPriceAsync(party,product.Id,s.UserId))!.LastSale!;
        Assert.Equal(0,price.EffectiveUnitPrice); Assert.False(price.CanApplyEffectiveUnitPrice); Assert.True(price.IsApproximate);
        await new SaleService(db).PostAsync(Guid.NewGuid(),s.UserId,new(party,Day,null,[new(product.Id,1,0,0,PriceMode.TaxExclusive)]));
        var free=(await Query(db).LastPriceAsync(party,product.Id,s.UserId))!.LastSale!;
        Assert.Equal(0,free.EffectiveUnitPrice); Assert.True(free.CanApplyEffectiveUnitPrice); Assert.False(free.IsApproximate);
    }
    [PostgresFact]
    public async Task Tenant_rls_hides_both_repeat_and_history_even_when_identifiers_are_known()
    {
        var (s,party)=await Seed(); var (other,otherParty)=await Seed(); await using var db=database.Context(s.TenantId);
        var sale=(await new SaleService(db).PostAsync(Guid.NewGuid(),s.UserId,new(party,Day,null,[new(s.ProductId,1,100,20,PriceMode.TaxInclusive)]))).Sale;
        await using var foreign=database.Context(other.TenantId);
        Assert.Null(await Query(foreign).RepeatAsync(sale.Id,other.UserId)); Assert.Null(await Query(foreign).LastPriceAsync(party,s.ProductId,other.UserId));
        Assert.Null(await Query(foreign).LastPriceAsync(otherParty,s.ProductId,other.UserId));
    }
    [PostgresFact]
    public async Task Api_price_and_repeat_follow_cashier_own_sales_scope_and_exclude_employee_and_revoked_membership()
    {
        using var app=new ApiHarness(database); using var owner=app.Client(); using var cashier=app.Client(); using var employee=app.Client(); using var anon=app.Client();
        await ApiHarness.RegisterAsync(owner); var uid=await ApiHarness.RegisterAsync(cashier); var employeeId=await ApiHarness.RegisterAsync(employee);
        var tenant=await ApiHarness.CreateTenantAsync(owner); var mid=await ApiHarness.AddEmployeeAsync(owner,tenant,uid); await ApiHarness.AddEmployeeAsync(owner,tenant,employeeId);
        await using(var db=database.Context(tenant)) { var member=await db.Memberships.SingleAsync(x=>x.Id==mid); member.ConfigureSalesAccess(MembershipRole.Cashier,false,true,false,false,true,0); await db.SaveChangesAsync(); }
        var root=$"/api/v1/tenants/{tenant}";
        using var created=await ApiHarness.SendAsync(owner,HttpMethod.Post,root+"/products",new{sku="MEMORY",name="Hizmet",kind="Service",unitPrice=100,taxRate=20,priceMode="TaxInclusive"}); await ApiHarness.StatusAsync(created,HttpStatusCode.Created);
        var product=(await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var createdParty=await ApiHarness.SendAsync(owner,HttpMethod.Post,root+"/parties",new{code="MEM",name="Müşteri",isCustomer=true}); await ApiHarness.StatusAsync(createdParty,HttpStatusCode.Created);
        var party=(await createdParty.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        object Sale(decimal price)=>new{customerId=party,operationDate="2026-10-25",reference="PRIVATE REFERENCE",lines=new[]{new{productId=product,quantity=1,unitPrice=price,taxRate=20,priceMode="TaxInclusive"}}};
        using var own=await ApiHarness.SendAsync(cashier,HttpMethod.Post,root+"/sales",Sale(90),Guid.NewGuid()); await ApiHarness.StatusAsync(own,HttpStatusCode.Created); var ownId=(await own.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var ownerSale=await ApiHarness.SendAsync(owner,HttpMethod.Post,root+"/sales",Sale(115),Guid.NewGuid()); await ApiHarness.StatusAsync(ownerSale,HttpStatusCode.Created); var ownerId=(await ownerSale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var path=root+$"/sales/last-customer-price?customerId={party}&productId={product}";
        var personal=await cashier.GetFromJsonAsync<JsonElement>(path); Assert.Equal(90,personal.GetProperty("lastSale").GetProperty("unitPrice").GetDecimal());
        var all=await owner.GetFromJsonAsync<JsonElement>(path); Assert.Equal(115,all.GetProperty("lastSale").GetProperty("unitPrice").GetDecimal());
        using var allowed=await cashier.GetAsync(root+$"/sales/{ownId}/repeat-template"); await ApiHarness.StatusAsync(allowed,HttpStatusCode.OK);
        var json=await allowed.Content.ReadAsStringAsync(); Assert.DoesNotContain("PRIVATE",json); Assert.DoesNotContain("cost",json.ToLowerInvariant()); Assert.DoesNotContain("reference",json.ToLowerInvariant());
        using var other=await cashier.GetAsync(root+$"/sales/{ownerId}/repeat-template"); await ApiHarness.StatusAsync(other,HttpStatusCode.NotFound);
        using var denied=await employee.GetAsync(path); await ApiHarness.StatusAsync(denied,HttpStatusCode.Forbidden);
        using var deniedRepeat=await employee.GetAsync(root+$"/sales/{ownId}/repeat-template"); await ApiHarness.StatusAsync(deniedRepeat,HttpStatusCode.Forbidden);
        using var anonymous=await anon.GetAsync(path); await ApiHarness.StatusAsync(anonymous,HttpStatusCode.Unauthorized);
        using var missing=await owner.GetAsync(root+"/sales/last-customer-price"); await ApiHarness.StatusAsync(missing,HttpStatusCode.BadRequest);
        var another=await ApiHarness.CreateTenantAsync(owner); using var cross=await owner.GetAsync($"/api/v1/tenants/{another}/sales/{ownerId}/repeat-template"); await ApiHarness.StatusAsync(cross,HttpStatusCode.NotFound);
        using var revoke=await ApiHarness.SendAsync(owner,HttpMethod.Delete,root+$"/memberships/{mid}"); await ApiHarness.StatusAsync(revoke,HttpStatusCode.NoContent);
        using var revoked=await cashier.GetAsync(path); await ApiHarness.StatusAsync(revoked,HttpStatusCode.Forbidden);
    }
}
