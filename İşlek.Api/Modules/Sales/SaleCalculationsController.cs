using Islek.Api.Modules.Sales.Contracts;
using Islek.Domain.Sales;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Sales;

[ApiController]
[Route("api/v1/sales/calculations")]
public sealed class SaleCalculationsController : ControllerBase
{
    /// <summary>Bir TRY satış satırını hesaplar; satış veya hareket kaydı oluşturmaz.</summary>
    [HttpPost("line")]
    [ProducesResponseType<SaleLineAmounts>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public ActionResult<SaleLineAmounts> CalculateLine(CalculateSaleLineRequest request)
    {
        try { return Ok(SaleCalculator.CalculateLine(request.Quantity!.Value, request.UnitPrice!.Value,
            request.TaxRate!.Value, request.PriceMode!.Value, request.DiscountKind, request.DiscountValue)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
