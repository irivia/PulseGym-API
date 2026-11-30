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
    private DateTime _starts_at = DateTime.MinValue;
    private int booked_count = 0;
    private Queue<Booking> waitlist = new();
    public string id { get; set; }
    public string name { get; set; }
    public int capacity { get; set; }
    public string starts_at {
        get => _starts_at.ToISOUtcString();
        set {
            DateTime? dt = value.ToISOUtcDateTime();
            if (dt is not null) {
                _starts_at = (DateTime)dt;
            }
        }
    }

    private Class()
    {
    }
    public static Class? Construct(ClassDto dto)
    {
        Class cls = new();
        if (dto.id.Length == 0 || dto.capacity < 1)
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

    public int Book(Booking booking)
    {
        if (booked_count >= capacity) {
            waitlist.Enqueue(booking);
            return waitlist.Count;
        }
        booked_count += 1;
        return 0;
    }

    public Booking? CancelBooking()
    {
        if (waitlist.Count > 0) {
            return waitlist.Dequeue();
        }
        booked_count -= 1;
        return null;
    }

    public int GetBookedCount()
    {
        return booked_count;
    }
}