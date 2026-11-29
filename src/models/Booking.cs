using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.models;

public class Booking
{
    public string? ClassId;
    public Class? Class;
    public int MemberId;
    public Member? Member;
}