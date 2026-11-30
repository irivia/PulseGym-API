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
    private DateTime _membership_expires_at = DateTime.MinValue;
    public string id  { get; set; }
    public string name { get; set; }
    public string membership_expires_at {
        get => _membership_expires_at.ToISOUtcString();
        set {
            DateTime? dt = value.ToISOUtcDateTime();
            if (dt is not null) {
                _membership_expires_at = (DateTime)dt;
            }
        }
    }

    private Member()
    {
    }

    public static Member? Construct(MemberDto dto)
    {
        Member m = new();
        if (dto.id.Length == 0)
            return null;
        DateTime? dt = dto.membership_expires_at.ToISOUtcDateTime();
        if (dt is null)
            return null;
        m.id = dto.id;
        m.name = dto.name;
        m._membership_expires_at = (DateTime)dt;

        return m;
    }

    public bool IsMembershipActive()
    {
        return _membership_expires_at > DateTime.UtcNow;
    }
}