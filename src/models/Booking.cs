using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using PulseGym.src.dtos;

namespace PulseGym.src.models;

public class Booking
{
    [Key]public int id { get; set; }
    public string ClassId { get; set; }
    public string MemberId { get; set; }
    public string status { get; set; }
    public static readonly string StatusBooked = "booked";
    public static readonly string StatusCancelled = "cancelled";
    public static readonly string StatusWaitlisted = "waitlisted";
    public static readonly string StatusSkipped = "skipped";

    private Booking()
    {
    }
    public Booking(Member member, Class cls)
    {
        MemberId = member.id;
        ClassId = cls.id;
    }

    public void SetBooked()
    {
        status = StatusBooked;
    }

    public bool IsBooked()
    {
        return status == StatusBooked;
    }

    public void SetCancelled()
    {
        status = StatusCancelled;
    }

    public bool IsCancelled()
    {
        return status == StatusCancelled;
    }

    public void SetWaitlisted()
    {
        status = StatusWaitlisted;
    }

    public void SetSkipped()
    {
        status = StatusSkipped;
    }

    public bool IsSkipped()
    {
        return status == StatusSkipped;
    }
    public bool IsWaitlisted()
    {
        return status == StatusWaitlisted;
    }

    public string ID()
    {
        return id.ToString();
    }

    public BookingDto ToDto()
    {
        return new BookingDto(ID(), ClassId, MemberId, status);
    }
}