using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PulseGym.src.models;

namespace PulseGym.src.data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) 
    {
    }

    public DbSet<Member> members => Set<Member>();
    public DbSet<Class> classes => Set<Class>();
    public DbSet<Booking> bookings => Set<Booking>();
}