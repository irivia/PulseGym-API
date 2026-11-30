using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record BookingDeleteDto(
    string booking_id,
    string status,
    string? promoted_booking_id
);