using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record GetBookingDto(
    string booking_id,
    string class_id,
    string member_id,
    string status,
    int? waitlist_position
);