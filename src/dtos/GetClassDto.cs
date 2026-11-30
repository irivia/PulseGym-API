using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record GetClassDto(
    string id,
    string name,
    int capacity,
    int booked_count,
    string[] booked_member_ids,
    ClassWaitListDto[] waitlist
);