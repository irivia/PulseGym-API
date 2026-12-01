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
    public static BookClassResults BookClass(string class_id, string member_id, AppDbContext db, out Booking? new_booking)
    {
        Class? cls;
        Member? mem;
        new_booking = null;

        if ((cls = db.classes.Find(class_id)) is null) 
            return BookClassResults.ClassNotFound;
        if ((mem = db.members.Find(member_id)) is null)
            return BookClassResults.MemberNotFound;
        if (db.GetBooking(class_id, member_id) is not null)
            return BookClassResults.AlreadyBooked;
        if (mem.IsMembershipActive() == false)
            return BookClassResults.MembershipExpired;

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
            new_booking.waitlist_position = db.GetWaitlistPosition(class_id);
        }

        db.bookings.Add(new_booking);
        db.SaveChanges();

        return result;
    }

    public static CancelBookingResults CancelBooking(int booking_id, AppDbContext db, out Booking? promoted_booking)
    {
        Booking? booking = db.bookings.Find(booking_id);
        promoted_booking = null;
        
        if (booking is null)
            return CancelBookingResults.BookingNotFound;
        if (booking.IsCancelled())
            return CancelBookingResults.AlreadyCancelled;

        if (booking.IsBooked() || booking.IsWaitlisted()) {
            bool isbooked = booking.IsBooked();
            booking.SetCancelled();
            Class? cls = db.classes.Find(booking.ClassId);
            var valid_and_expired_bookings = db.GroupWaitlistedBookingsByValidity(booking.ClassId);
            foreach (var b in valid_and_expired_bookings[false]) {
                b.SetSkipped();
            }
            if (isbooked) {
                promoted_booking = valid_and_expired_bookings[true].FirstOrDefault();
                if (promoted_booking is not null) {
                    promoted_booking.SetBooked();
                    promoted_booking.waitlist_position = 0;
                }
                else {
                    cls?.DecrementBookedCount();
                }
            }
            int i = 1;
            foreach (var b in db.GetWaitlistedBookings(booking.ClassId)) {
                b.waitlist_position = i++;
            }
        }

        db.SaveChanges();

        return CancelBookingResults.Cancelled;
    }

    public static GetBookingDto GetBooking(Booking booking, AppDbContext db)
    {
        return new(booking.ID(), booking.ClassId, booking.MemberId, booking.status, booking.waitlist_position);
    }
}