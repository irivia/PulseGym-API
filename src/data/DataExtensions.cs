using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace PulseGym.src.data;

public static class DataExtensions
{
    public static void AddDbContext(this WebApplicationBuilder builder)
    {
        var connection_string = builder.Configuration
            .GetConnectionString("DefaultConnection");
        builder.Services.AddSqlite<AppDbContext>(connection_string);
    }
    
    public static void MigrateDb(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db_context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db_context.Database.Migrate();
    }    
}