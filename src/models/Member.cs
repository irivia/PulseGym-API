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
    public string id  { get; set; }
    public string name { get; set; }
    public string membership_expires_at { get; set; }

    private Member()
    {
    }

    public static Member? Construct(MemberDto dto)
    {
        Member m = new();
        if (dto.id.Length == 0)
            return null;
        if (dto.membership_expires_at.ToISOUtcDateTime() is null)
            return null;
        m.id = dto.id;
        m.name = dto.name;
        m.membership_expires_at = dto.membership_expires_at;

        return m;
    }

    public bool IsMembershipActive()
    {
        return (membership_expires_at.ToISOUtcDateTime() ?? DateTime.MinValue) > DateTime.UtcNow;
    }
}