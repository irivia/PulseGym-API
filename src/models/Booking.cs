using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.models;

public class Booking
{
    public int id { get; set; }
    public string ClassId { get; set; }
    public Class Class { get; set; }
    public string MemberId { get; set; }
    public Member Member { get; set; }

    private Booking()
    {
    }
    public Booking(int id, Member member, Class cls)
    {
        this.id = id;
        Member = member;
        Class = cls;
        MemberId = member.id;
        ClassId = cls.id;
    }
}