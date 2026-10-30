using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Payments;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Islek.Api.Modules.Payments;
public sealed record CollectionPartRequest([Required,EnumDataType(typeof(CollectionTarget))] CollectionTarget? Kind, Guid Id, [Required] decimal? Amount);
public sealed record CollectionRequest(Guid AccountId, [Required] decimal? Amount, [Required,EnumDataType(typeof(PaymentMethod))] PaymentMethod? Method,
    [Required] DateOnly? OperationDate, [Required,MinLength(1),MaxLength(100)] List<CollectionPartRequest> Allocations, [StringLength(200)] string? Reference = null);
[ApiController]
[TenantAccess]
[Authorize(Policy="TenantOwner")]
[Route("api/v1/tenants/{tenantId:guid}/parties/{customerId:guid}/collections")]
public sealed class CustomerCollectionsController(IslekDbContext db,IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> History(Guid customerId,[FromQuery,Range(0,int.MaxValue)] int offset=0,[FromQuery,Range(1,100)] int limit=25,CancellationToken ct=default)
    {
        try { var result=await new CustomerCollectionService(db).HistoryAsync(customerId,offset,limit,ct); return result is null ? NotFound() : Ok(result); }
        catch(ArgumentException ex) { return Problem(statusCode:400,title:ex.Message); }
    }
    [HttpGet("open-items")]
    public async Task<IActionResult> Open(Guid customerId,[FromQuery,Range(0,int.MaxValue)] int offset=0,[FromQuery,Range(1,100)] int limit=100,CancellationToken ct=default)
    {
        try { var result=await new CustomerCollectionService(db).OpenAsync(customerId,offset,limit,ct); return result is null ? NotFound() : Ok(result); }
        catch(ArgumentException ex) { return Problem(statusCode:400,title:ex.Message); }
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid customerId,Guid id,CancellationToken ct)
    {
        var result=await new CustomerCollectionService(db).GetAsync(customerId,id,ct); return result is null ? NotFound() : Ok(result);
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid customerId,CollectionRequest request,CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(),"D",out var key)||key==Guid.Empty) return Problem(statusCode:400,title:"Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        if(request.Allocations.Any(x=>x is null)) return Problem(statusCode:400,title:"Dağıtım kalemi boş olamaz.");
        try {
            var service=new CustomerCollectionService(db);
            var result=await service.PostAsync(customerId,key,user.UserId!.Value,new(request.AccountId,request.Amount!.Value,request.Method!.Value,request.OperationDate!.Value,
                request.Allocations.Select(x=>new CollectionPart(x.Kind!.Value,x.Id,x.Amount!.Value)).ToArray(),request.Reference),ct);
            if(result is null) return NotFound(); var body=await service.GetAsync(customerId,result.Value.Id,ct);
            return result.Value.Replayed ? Ok(body) : CreatedAtAction(nameof(Get),new{tenantId=db.CurrentTenantId,customerId,id=result.Value.Id},body);
        }
        catch(CollectionChangedException) { return Problem(statusCode:409,title:"Seçilen kalemin kalan tutarı değişti veya kalem bu müşteride açık değil. Güncel listeyi kontrol edin.",extensions:new Dictionary<string,object?>{["code"]="collection_items_changed"}); }
        catch(CollectionConflictException) { return Problem(statusCode:409,title:"Bu işlem anahtarı farklı bir tahsilat için kullanılmış.",extensions:new Dictionary<string,object?>{["code"]="collection_conflict"}); }
        catch(ArgumentException ex) { return Problem(statusCode:400,title:ex.Message); }
    }
}
