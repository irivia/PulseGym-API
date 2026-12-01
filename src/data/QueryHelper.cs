using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PulseGym.src.booking;
using PulseGym.src.dtos;
using PulseGym.src.models;

namespace PulseGym.src.data;

public static class QueryHelper
{
    public static Booking? GetBooking(this AppDbContext db, string class_id, string member_id)
    {
        return db.bookings.FirstOrDefault(b => b.ClassId == class_id && b.MemberId == member_id);
    }

    public static List<Booking> GetWaitlistedBookings(this AppDbContext db, string class_id)
    {
        return db.bookings
            .Where(b => b.ClassId == class_id && b.status == Booking.StatusWaitlisted)
            .OrderBy(b => b.waitlist_position)
            .ToList();
    }

    public static int GetWaitlistPosition(this AppDbContext db, string class_id)
    {
        return db.bookings
        .Where(b => b.ClassId == class_id && b.status == Booking.StatusWaitlisted)
        .ToList()
        .Count();
    }

    public static ILookup<bool, Booking> GroupWaitlistedBookingsByValidity(this AppDbContext db, string class_id)
    {
        HashSet<string> expired_mem_ids = db.GetExpiredMemberIDs();
        return db.GetWaitlistedBookings(class_id)
        .ToLookup(b => !expired_mem_ids.Contains(b.MemberId));
    }

    public static HashSet<string> GetExpiredMemberIDs(this AppDbContext db)
    {
        return db.members
            .ToList()
            .Where(m => (m.membership_expires_at.ToISOUtcDateTime() ?? DateTime.MinValue) <= DateTime.UtcNow)
            .Select(m => m.id)
            .ToHashSet();
    }

    public static GetClassDto GetClassWithWaitlist(this AppDbContext db, Class cls)
    {
        var bookings = db.bookings
            .Where(b => b.ClassId == cls.id)
            .ToList();
        string[] booked_mem_ids = bookings
            .Where(b => b.status == Booking.StatusBooked)
            .Select(b => b.MemberId)
            .ToArray();
        ClassWaitListDto[] waitlist = bookings
            .Where(b => b.status == Booking.StatusWaitlisted)
            .OrderBy(b => b.waitlist_position)
            .Select((b, i) => new ClassWaitListDto(b.ID(), b.MemberId, i + 1))
            .ToArray();
        return new(
            cls.id, 
            cls.name,
            cls.capacity,
            cls.booked_count,
            booked_mem_ids,
            waitlist
        );
    }
}