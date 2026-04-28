using DatabaseAPI.DTOs;

namespace DatabaseAPI.Services;

public interface IAppointmentService
{
    Task<IEnumerable<AppointmentListDto>> GetAllAsync(string? status, string? patientLastName, CancellationToken cancellationToken);
    Task<AppointmentDetailsDto> GetByIdAsync(int idAppointment, CancellationToken cancellationToken = default);
    Task<AppointmentDetailsDto> AddAsync(CreateAppointmentRequestDto dto, CancellationToken cancellationToken);
    Task UpdateAsync(int id, UpdateAppointmentRequestDto dto, CancellationToken cancellationToken);
    Task RemoveAsync(int id, CancellationToken cancellationToken);
}