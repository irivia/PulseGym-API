using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record BookingDto(
    string booking_id,
    string class_id,
    string member_id,
    string status
);