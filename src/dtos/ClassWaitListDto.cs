using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record ClassWaitListDto(
    string booking_id,
    string member_id,
    int position
);