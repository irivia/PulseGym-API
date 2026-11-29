using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PulseGym.src.dtos;

public record ErrorDto(
    string code,
    string message
);