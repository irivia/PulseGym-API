using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record ClassDto(
    string id,
    string name,
    int capacity,
    string starts_at
);