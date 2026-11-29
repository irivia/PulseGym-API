using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record MemberDto(
    string id,
    string name,
    string membership_expires_at
);