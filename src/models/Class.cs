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
    private int booked_count { get; set; } = 0;
    private Queue<Member> waitlist { get; set; } = new();
    public string starts_at => _starts_at.ToISOUtcString();

    private Class()
    {
    }
    public static Class? Construct(ClassDto dto)
    {
        Class cls = new();
        if (dto.id.Length == 0)
            return null;
        DateTime? dt = dto.starts_at.ToISOUtcDateTime();
        if (dt is null)
            return null;
        cls.id = dto.id;
        cls.name = dto.name;
        cls._starts_at = (DateTime)dt;
        cls.capacity = dto.capacity;

        return cls;
    }
}