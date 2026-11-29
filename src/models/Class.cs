using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using PulseGym.src.dtos;

namespace PulseGym.src.models;

public class Class
{
    private DateTime _starts_at = DateTime.MinValue;
    public string id { get; set; }
    public string name { get; set; }
    public int capacity { get; set; }
    public string starts_at {
        get => _starts_at.ToISOUtcString();
        set => _starts_at = value.ToISOUtcDateTime();
    }

    private Class()
    {
    }
    public Class(ClassDto dto)
    {
        id = dto.id;
        name = dto.name;
        capacity = dto.capacity;
        starts_at = dto.starts_at;
    }
}