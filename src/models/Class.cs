using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using PulseGym.src.data;
using PulseGym.src.dtos;

namespace PulseGym.src.models;

public class Class
{
    public string id { get; set; }
    public string name { get; set; }
    public int capacity { get; set; }
    public int booked_count { get; set; }
    public string starts_at { get; set; }

    private Class()
    {
    }
    public static Class? Construct(ClassDto dto)
    {
        Class cls = new();
        if (dto.id.Length == 0 || dto.capacity < 1)
            return null;
        if (dto.starts_at.ToISOUtcDateTime() is null)
            return null;
        
        cls.starts_at = dto.starts_at;
        cls.id = dto.id;
        cls.name = dto.name;
        cls.capacity = dto.capacity;
        cls.booked_count = 0;

        return cls;
    }

    public void IncrementBookedCount()
    {
        booked_count += 1;
    }

    public void DecrementBookedCount()
    {
        booked_count -= 1;
    }
}