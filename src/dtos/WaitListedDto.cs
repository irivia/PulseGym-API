using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record WaitListedDto(
    string status,
    int waitlist_position
);