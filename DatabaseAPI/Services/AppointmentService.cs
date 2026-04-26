namespace DatabaseAPI.Services;

public class AppointmentService
{
    public async Task<IEnumerable<StudentDto>> GetAllAsync(string? firstName, string? lastName, CancellationToken cancellationToken)
    {
        var result = new List<StudentDto>();
        
        var sqlCommand = new StringBuilder("""
                                           select Id, FirstName, LastName, Pesel, Phone, Email 
                                           from student
                                           """);
        var conditions = new List<string>();
        var parameters = new List<SqlParameter>();

        if (firstName is not null)
        {
            conditions.Add("FirstName = @FirstName");
            parameters.Add(new SqlParameter("@FirstName", firstName));
        }

        if (lastName is not null)
        {
            conditions.Add("LastName = @LastName");
            parameters.Add(new SqlParameter("@LastName", lastName));
        }

        if (parameters.Count > 0)
        {
            sqlCommand.Append(" WHERE ");
            sqlCommand.Append(string.Join(" AND ", conditions));
        }
        
        await using var connection = new SqlConnection(configuration.GetConnectionString("Default"));
        await using var command = new SqlCommand();

        command.Connection = connection;
        command.CommandText = sqlCommand.ToString();
        command.Parameters.AddRange(parameters.ToArray());

        await connection.OpenAsync(cancellationToken);
        
        var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new StudentDto
            {
                Id = reader.GetInt32(0),
                FirstName = reader.GetString(1),
                LastName = reader.GetString(2),
                Pesel = reader.GetString(3),
                Phone = await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetString(4),
                Email = await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetString(5),
            });
        }
        
        return result;
    }
}