
using DatabaseAPI.DTOs;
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
    
    [HttpPost]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateAppointmentRequestDto dto,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var newAppointment = await service.AddAsync(dto, cancellationToken);
            return Created($"/api/appointments/{newAppointment.IdAppointment}", newAppointment);
        }
        catch (NotFoundException e)
        {
            return NotFound(e.Message);
        }
        catch (InvalidOperationException e)
        {
            return Conflict(e.Message);
        }
    }
    
    [HttpPut("{idAppointment:int}")]
    public async Task<IActionResult> UpdateAsync([FromRoute] int idAppointment, [FromBody] UpdateAppointmentRequestDto dto, CancellationToken cancellationToken = default)
    {
        try
        {
            await service.UpdateAsync(idAppointment, dto, cancellationToken);
            return NoContent();
        }
        catch (NotFoundException e)
        {
            return NotFound(e.Message);
        }
        catch (InvalidOperationException e)
        {
            return Conflict(e.Message);
        }
    }
    
    [HttpDelete("{idAppointment:int}")]
    public async Task<IActionResult> DeleteAsync([FromRoute] int idAppointment, CancellationToken cancellationToken = default)
    {
        try
        {
            await service.RemoveAsync(idAppointment, cancellationToken);
            return NoContent();
        }
        catch (NotFoundException e)
        {
            return NotFound(e.Message);
        }
        catch (InvalidOperationException e)
        {
            return Conflict(e.Message);
        }
    }
}