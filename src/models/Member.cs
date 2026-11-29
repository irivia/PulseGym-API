using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Globalization;
using PulseGym.src.dtos;
using PulseGym.src;

namespace PulseGym.src.models;

public class Member
{
    private int _id = - 1;
    DateTime _membership_expires_at = DateTime.MinValue;
    public string id => $"m-{_id:D3}";
    public string name { get; set; }
    public string membership_expires_at {
        get => _membership_expires_at.ToISOUtcString();
        set => _membership_expires_at = value.ToISOUtcDateTime();
    }

    public Member(MemberDto dto)
    {
        _id = Int32.Parse(dto.id.AsSpan(2));
        name = dto.name;
        membership_expires_at = dto.membership_expires_at;
    }    
}