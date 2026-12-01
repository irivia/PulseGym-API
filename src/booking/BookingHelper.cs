using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PulseGym.src.data;
using PulseGym.src.dtos;
using PulseGym.src.models;

namespace PulseGym.src.booking;

public enum BookClassResults {
    BookingSucceeded,
    BookingWaitlisted,
    MemberNotFound,
    ClassNotFound,
    AlreadyBooked,
    MembershipExpired,
}

public enum CancelBookingResults {
    Cancelled,
    BookingNotFound,
    AlreadyCancelled,
}

public static class BookingHelper
{
    public static async Task<(BookClassResults, Booking?)> BookClass(string class_id, string member_id, AppDbContext db)
    {
        Class? cls;
        Member? mem;
        Booking? new_booking = null;

        if ((cls = await db.classes.FindAsync(class_id)) is null) 
            return (BookClassResults.ClassNotFound, new_booking);
        if ((mem = await db.members.FindAsync(member_id)) is null)
            return (BookClassResults.MemberNotFound, new_booking);
        if (db.GetBooking(class_id, member_id) is not null)
            return (BookClassResults.AlreadyBooked, new_booking);
        if (mem.IsMembershipActive() == false)
            return (BookClassResults.MembershipExpired, new_booking);

        new_booking = new(class_id, member_id);
        BookClassResults result;

        if (cls.booked_count < cls.capacity) {
            new_booking.SetBooked();
            cls.IncrementBookedCount();
            result = BookClassResults.BookingSucceeded;
        } 
        else {
            result = BookClassResults.BookingWaitlisted;
            new_booking.SetWaitlisted();
            new_booking.waitlist_position = db.GetWaitlistPosition(class_id) + 1;
        }

        await db.bookings.AddAsync(new_booking);
        await db.SaveChangesAsync();

        return (result, new_booking);
    }

    public static async Task<(CancelBookingResults, Booking?)> CancelBooking(int booking_id, AppDbContext db)
    {
        Booking? booking = await db.bookings.FindAsync(booking_id);
        Booking? promoted_booking = null;
        
        if (booking is null)
            return (CancelBookingResults.BookingNotFound, promoted_booking);
        if (booking.IsCancelled())
            return (CancelBookingResults.AlreadyCancelled, promoted_booking);

        if (booking.IsBooked() || booking.IsWaitlisted()) {
            bool isbooked = booking.IsBooked();
            booking.SetCancelled();
            var waitlist = db.GetWaitlistedBookings(booking.ClassId);
            Dictionary<string, Member> members_by_id = db.members 
                .ToDictionary(m =>  m.id, m => m );
            foreach (var b in waitlist) {
                if (members_by_id.TryGetValue(b.MemberId, out Member mem) 
                    && mem.IsMembershipActive()) {
                    if (isbooked) {
                        promoted_booking = b;
                        promoted_booking.SetBooked();
                        promoted_booking.waitlist_position = 0;
                    }
                    break;
                }
                b.SetSkipped();
            }
            if (isbooked && promoted_booking is null) {
                Class? cls = await db.classes.FindAsync(booking.ClassId);
                cls?.DecrementBookedCount();
            }
            int i = 1;
            foreach (var b in db.GetWaitlistedBookings(booking.ClassId)) {
                b.waitlist_position = i++;
            }
        }

        await db.SaveChangesAsync();

        return (CancelBookingResults.Cancelled, promoted_booking);
    }

    public static GetBookingDto GetBooking(Booking booking, AppDbContext db)
    {
        return new(
            booking.ID(), 
            booking.ClassId,
            booking.MemberId,
            booking.status,
            booking.IsWaitlisted() ? booking.waitlist_position : (int?)null
        );
    }
}