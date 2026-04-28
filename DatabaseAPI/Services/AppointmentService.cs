using System.Text;
using DatabaseAPI.DTOs;
using DatabaseAPI.Exceptions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace DatabaseAPI.Services;

public class AppointmentService : IAppointmentService
{
    private readonly string _connectionString;

    public AppointmentService(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Default")
                            ?? throw new InvalidOperationException("Connection string not found.");
    }

    public async Task<IEnumerable<AppointmentListDto>> GetAllAsync(string? status, string? patientLastName,
        CancellationToken cancellationToken)
    {
        var result = new List<AppointmentListDto>();

        var sqlCommand = new StringBuilder("""
                                           SELECT
                                               a.IdAppointment,
                                               a.AppointmentDate,
                                               a.Status,
                                               a.Reason,
                                               p.FirstName + N' ' + p.LastName AS PatientFullName,
                                               p.Email AS PatientEmail
                                           FROM dbo.Appointments a
                                           JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                                           """);
        var conditions = new List<string>();
        var parameters = new List<SqlParameter>();

        if (status is not null)
        {
            conditions.Add("(@Status IS NULL OR a.Status = @Status)");
            parameters.Add(new SqlParameter("@Status", status));
        }

        if (patientLastName is not null)
        {
            conditions.Add("(@PatientLastName IS NULL OR p.LastName = @PatientLastName)");
            parameters.Add(new SqlParameter("@PatientLastName", patientLastName));
        }

        if (parameters.Count > 0)
        {
            sqlCommand.Append(" WHERE ");
            sqlCommand.Append(string.Join(" AND ", conditions));
        }

        sqlCommand.Append(" ORDER BY a.AppointmentDate;");

        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand();

        command.Connection = connection;
        command.CommandText = sqlCommand.ToString();
        command.Parameters.AddRange(parameters.ToArray());

        await connection.OpenAsync(cancellationToken);

        var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(0),
                AppointmentDate = reader.GetDateTime(1),
                Status = reader.GetString(2),
                Reason = reader.GetString(3),
                PatientFullName = reader.GetString(4),
                PatientEmail = reader.GetString(5)
            });
        }

        return result;
    }

    public async Task<AppointmentDetailsDto> GetByIdAsync(int idAppointment,
        CancellationToken cancellationToken = default)
    {
        AppointmentDetailsDto? result = null;

        const string sqlCommand = """
                                    SELECT
                                      a.IdAppointment,
                                      p.Email AS PatientEmail,
                                      p.PhoneNumber As PatientPhoneNumber,
                                      d.LicenseNumber As DoctorLicenseNumber,
                                      a.InternalNotes,
                                      a.CreatedAt
                                  FROM dbo.Appointments a
                                  JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                                  JOIN dbo.Doctors d ON d.IdDoctor = a.IdDoctor
                                  WHERE a.IdAppointment = @IdAppointment
                                  """;

        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand();

        command.Connection = connection;
        command.CommandText = sqlCommand;
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        await connection.OpenAsync(cancellationToken);

        var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            result ??= new AppointmentDetailsDto
            {
                IdAppointment = reader.GetInt32(0),
                PatientEmail = reader.GetString(1),
                PatientPhoneNumber = reader.GetString(2),
                DoctorLicenseNumber = reader.GetString(3),
                InternalNotes = await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetString(4),
                CreatedAt = reader.GetDateTime(5),
            };

        }

        if (result is null)
        {
            throw new NotFoundException($"Student with id {idAppointment} not found");
        }

        return result;
    }

    public async Task<AppointmentDetailsDto> AddAsync(CreateAppointmentRequestDto dto,
        CancellationToken cancellationToken = default)
    {
        dto.AppointmentDate = dto.AppointmentDate.AddMilliseconds(-dto.AppointmentDate.Millisecond);

        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand();

        await connection.OpenAsync(cancellationToken);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        command.Connection = connection;
        command.Transaction = (SqlTransaction)transaction;

        try
        {
            command.CommandText = "select isActive from Patients where IdPatient = @IdPatient";
            command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
            var patientActive = await command.ExecuteScalarAsync(cancellationToken);
            if (patientActive is null)
            {
                throw new NotFoundException($"Patient with id {dto.IdPatient} not found");
            }

            if (!(bool)patientActive)
            {
                throw new InvalidOperationException($"Patient with id {dto.IdPatient} is not active");
            }

            command.Parameters.Clear();

            command.CommandText = "select isActive from Doctors where IdDoctor = @IdDoctor";
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            var doctorActive = await command.ExecuteScalarAsync(cancellationToken);
            if (doctorActive is null)
            {
                throw new NotFoundException($"Doctor with id {dto.IdDoctor} not found");
            }

            if (!(bool)doctorActive)
            {
                throw new InvalidOperationException($"Doctor with id {dto.IdDoctor} is not active");
            }

            command.Parameters.Clear();

            if (dto.AppointmentDate < DateTime.Now)
            {
                throw new InvalidOperationException("Appointment date cannot be in the past.");
            }

            if (dto.Reason is null)
            {
                throw new InvalidOperationException("Reason cannot be null.");
            }

            if (dto.Reason.Length > 250)
            {
                throw new InvalidOperationException("Reason length cannot be more than 250 characters.");
            }

            command.CommandText =
                "select IdAppointment from Appointments where IdDoctor = @IdDoctor and AppointmentDate = @AppointmentDate";
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
            var existingAppointment = await command.ExecuteScalarAsync(cancellationToken);
            if (existingAppointment is not null)
            {
                throw new InvalidOperationException(
                    $"Doctor with id {dto.IdDoctor} already has a scheduled appointment on this date");
            }

            command.Parameters.Clear();

            command.CommandText = """
                                  insert into Appointments (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
                                  output inserted.IdAppointment
                                  values (@IdPatient, @IdDoctor, @AppointmentDate, N'Scheduled', @Reason)
                                  """;
            command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
            command.Parameters.AddWithValue("@Reason", dto.Reason);

            var newId = (int)await command.ExecuteScalarAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var newDto = GetByIdAsync(newId, cancellationToken);
            return newDto.Result;
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task UpdateAsync(int IdAppointment, UpdateAppointmentRequestDto dto, CancellationToken cancellationToken = default)
    {
        dto.AppointmentDate = dto.AppointmentDate.AddMilliseconds(-dto.AppointmentDate.Millisecond);
        
        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand();

        command.Connection = connection;
        await connection.OpenAsync(cancellationToken);

        command.CommandText = "select Status from Appointments where IdAppointment = @IdAppointment";
        command.Parameters.AddWithValue("@IdAppointment", IdAppointment);

        var status = await command.ExecuteScalarAsync(cancellationToken);
        if (status is null)
        {
            throw new NotFoundException($"Appointment with id {IdAppointment} not found");
        }

        command.Parameters.Clear();

        command.CommandText = "select isActive from Patients where IdPatient = @IdPatient";
        command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
        var patientActive = await command.ExecuteScalarAsync(cancellationToken);
        if (patientActive is null)
        {
            throw new NotFoundException($"Patient with id {dto.IdPatient} not found");
        }

        if (!(bool)patientActive)
        {
            throw new InvalidOperationException($"Patient with id {dto.IdPatient} is not active");
        }

        command.Parameters.Clear();

        command.CommandText = "select isActive from Doctors where IdDoctor = @IdDoctor";
        command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        var doctorActive = await command.ExecuteScalarAsync(cancellationToken);
        if (doctorActive is null)
        {
            throw new NotFoundException($"Doctor with id {dto.IdDoctor} not found");
        }

        if (!(bool)doctorActive)
        {
            throw new InvalidOperationException($"Doctor with id {dto.IdDoctor} is not active");
        }

        command.Parameters.Clear();

        if (!new[] { "Scheduled", "Completed", "Cancelled" }.Contains(dto.Status))
        {
            throw new InvalidOperationException($"Appointment status {dto.Status} is not valid");
        }

        if (!status.Equals("Completed"))
        {
            command.CommandText =
                "select IdAppointment from Appointments where IdDoctor = @IdDoctor and AppointmentDate = @AppointmentDate";
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
            var existingAppointment = await command.ExecuteScalarAsync(cancellationToken);
            if (existingAppointment is not null && !existingAppointment.Equals(IdAppointment))
            {
                throw new InvalidOperationException(
                    $"Doctor with id {dto.IdDoctor} already has a scheduled appointment on this date");
            }

            command.Parameters.Clear();
        }
        
        command.CommandText = """
                              update Appointments set
                              IdPatient = @IdPatient,
                              IdDoctor = @IdDoctor,
                              """;

        if (!status.Equals("Completed"))
        {
            command.CommandText += "AppointmentDate = @AppointmentDate,";
        }

        command.CommandText +=
            """
            Status = @Status,
            Reason = @Reason,
            InternalNotes = @InternalNotes
            where IdAppointment = @IdAppointment
            """;

        command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
        command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        command.Parameters.AddWithValue("@Status", dto.Status);
        command.Parameters.AddWithValue("@Reason", dto.Reason);
        command.Parameters.AddWithValue("@InternalNotes", dto.InternalNotes);
        command.Parameters.AddWithValue("@IdAppointment", IdAppointment);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
    
    public async Task RemoveAsync(int IdAppointment, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand();
        
        command.Connection = connection;
        
        await connection.OpenAsync(cancellationToken);
        
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        command.Transaction = (SqlTransaction)transaction;
        
        command.CommandText = "select Status from Appointments where IdAppointment = @IdAppointment";
        command.Parameters.AddWithValue("@IdAppointment", IdAppointment);
        
        try
        {
            var status = await command.ExecuteScalarAsync(cancellationToken);
            if (status is null)
            {
                throw new NotFoundException($"Appointment with id {IdAppointment} not found");
            }
            
            if (status.Equals("Completed"))
            {
                throw new InvalidOperationException($"Transaction has Completed status, cannot be removed");
            }

            command.Parameters.Clear();
        
            command.CommandText = "delete from Appointments where IdAppointment = @IdAppointment";
            command.Parameters.AddWithValue("@IdAppointment", IdAppointment);
            await command.ExecuteNonQueryAsync(cancellationToken);
            
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}