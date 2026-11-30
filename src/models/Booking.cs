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
    public Class Class { get; set; }
    public string MemberId { get; set; }
    public Member Member { get; set; }
    public string status { get; set; }
    public static readonly string StatusBooked = "booked";
    public static readonly string StatusCancelled = "cancelled";
    public static readonly string StatusWaitlisted = "waitlisted";

    private Booking()
    {
    }
    public Booking(Member member, Class cls)
    {
        Member = member;
        Class = cls;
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

    public bool IsWaitlisted()
    {
        return status == StatusWaitlisted;
    }



    public BookingDto ToDto()
    {
        return new BookingDto(id, ClassId, MemberId, status);
    }
}