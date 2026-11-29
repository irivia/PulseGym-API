using System.Linq.Expressions;
using PulseGym.src.dtos;
using PulseGym.src.data;
using PulseGym.src.endpoints;

var builder = WebApplication.CreateBuilder(args);

const string connection_string = "Data Source=app.db";

builder.Services.AddSqlite<AppDbContext>(connection_string);

var app = builder.Build();

app.MapEndPoints();

app.MigrateDb();

app.Run();
