
using DatabaseAPI.Exceptions;
using DatabaseAPI.Services;
using Microsoft.AspNetCore.Mvc;

namespace DatabaseAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AppointmentsController(IAppointmentService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status, 
        [FromQuery] string? patientLastName, 
        CancellationToken cancellationToken
    )
    {
        return Ok(await service.GetAllAsync(status, patientLastName, cancellationToken));
    }
    
    [HttpGet("{idAppointment:int}")]
    public async Task<IActionResult> GetByIdAsync([FromRoute] int idAppointment, CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await service.GetByIdAsync(idAppointment, cancellationToken));
        }
        catch (NotFoundException e)
        {
            return NotFound(e.Message);
        }
    }
}