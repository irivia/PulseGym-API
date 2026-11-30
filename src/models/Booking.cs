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
    private bool cancelled = false;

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

    public BookingDto ToDto()
    {
        return new BookingDto(id, ClassId, MemberId, cancelled ? "cancelled" : "booked");
    }

    public void Cancel()
    {
        cancelled = true;
    }

    public bool IsCancelled()
    {
        return cancelled;
    }
}