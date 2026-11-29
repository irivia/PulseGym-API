using System.Linq.Expressions;
using PulseGym.src.dtos;
using PulseGym.src.data;
using PulseGym.src.endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddDbContext();

var app = builder.Build();

app.MapEndPoints();
app.MigrateDb();
app.Run();