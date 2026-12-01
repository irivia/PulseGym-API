using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PulseGym.src.dtos;
using PulseGym.src.models;
using PulseGym.src.data;
using Microsoft.AspNetCore.Mvc;
using System.Reflection.Metadata.Ecma335;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Update;
using Microsoft.Net.Http.Headers;
using System.IO.Pipelines;
using PulseGym.src.booking;
using System.Xml.XPath;
using System.Collections.Concurrent;

namespace PulseGym.src.endpoints;

public static class EndPointManager
{
    private static ConcurrentDictionary<string, BookingResult> unique_keys = new();
    private static SemaphoreSlim member_post_lock = new(1, 1);
    private static SemaphoreSlim member_patch_lock = new(1, 1);
    private static SemaphoreSlim classes_lock = new(1, 1);
    private static SemaphoreSlim bookings_lock = new(1, 1);

    public enum BookingTag {
        Booked,
        Waitlisted
    }
    public struct BookingResult {
        public BookingTag tag { get; set; }
        public BookingDto booking { get; set; }
        public WaitListedDto waitlisted { get; set; }

        public BookingResult(BookingDto bookingdto)
        {
            tag = BookingTag.Booked;
            booking = bookingdto;
        }

        public BookingResult(WaitListedDto waitlistdto)
        {
            tag = BookingTag.Waitlisted;
            waitlisted = waitlistdto;
        }
    }
    record Error(
        ErrorDto error
    );
    static Error NewErr(string code, string message)
    {
        return new Error(
            new ErrorDto(code, message)
        );
    }    

    static async Task<IResult> Reset(AppDbContext db)
    {
        unique_keys.Clear();
        await db.members.ExecuteDeleteAsync();
        await db.classes.ExecuteDeleteAsync();
        await db.bookings.ExecuteDeleteAsync();
        await db.SaveChangesAsync();

        return Results.NoContent();
    }

    static async Task<IResult> GetMembers(AppDbContext db)
    {
        return Results.Ok(db.members);
    }

    static async Task<IResult> GetMemberById(string id, AppDbContext db)
    {
        return Results.Ok(await db.members.FindAsync(id));
    }

    static async Task<IResult> CreateMember(MemberDto mem_dto, AppDbContext db)
    {
        await member_post_lock.WaitAsync();
        try {
            Member? m = await db.members.FindAsync(mem_dto.id);
            if (m is not null) {
                return Results.Conflict(NewErr("member_exists",
                    $"member {mem_dto.id} already exists"));
            }
            Member? member = Member.Construct(mem_dto);
            if (member is null) {
                return Results.BadRequest(NewErr("invalid_request", "Missing or invalid input"));
            }
            await db.members.AddAsync(member);
            await db.SaveChangesAsync();
        } 
        finally {
            member_post_lock.Release();
        }
        return Results.Created("members", mem_dto);
    }

    static async Task<IResult> UpdateMember(string id, MemberPatchDto patches, AppDbContext db)
    {
        Member? m;
        await member_patch_lock.WaitAsync();
        try {
            m = await db.members.FindAsync(id);
            if (m is null) {
                return Results.NotFound();
            }
            if (patches.membership_expires_at.ToISOUtcDateTime() is null) {
                return Results.BadRequest(NewErr("invalid_request", "Invalid time format"));
            }
            m.membership_expires_at = patches.membership_expires_at;
            await db.SaveChangesAsync();
        } 
        finally {
            member_patch_lock.Release(); 
        }
        return Results.Ok(new MemberDto(m.id, m.name, m.membership_expires_at));
   }

    static async Task<IResult> CreateClass(ClassDto cls, AppDbContext db)
    {
        await classes_lock.WaitAsync();
        try {
            if (await db.classes.FindAsync(cls.id) is not null) {
                return Results.Conflict(NewErr("class_exists",
                    $"class {cls.id} already exists"));
            }
            Class? new_class = Class.Construct(cls);
            if (new_class is null) {
                return Results.BadRequest(NewErr("invalid_request", "Missing or invalid input"));
            }
            await db.classes.AddAsync(new_class);
            await db.SaveChangesAsync();
        } 
        finally {
            classes_lock.Release();
        }
        return Results.Created("classes", cls);
    }

    static IResult GetAllClasses(AppDbContext db)
    {
        return Results.Ok(db.classes);
    }

    static async Task<IResult> GetClass(string class_id, AppDbContext db)
    {
        Class? cls = await db.classes.FindAsync(class_id);
        if (cls is null)
            return Results.NotFound(NewErr("class_not_found", "Class doesn't exist")); 

        return Results.Ok(db.GetClassWithWaitlist(cls));
    }

    static async Task<IResult> BookClass(IHeaderDictionary header, string class_id, MemberKeyDto mem_dto, AppDbContext db)
    {
        if (!header.TryGetValue("Idempotency-Key", out var unique_key))
            return Results.BadRequest(NewErr("invalid_request", "Missing Idempotency-Key or bad body"));

        string route = $"classes/{class_id}/bookings";
        string member_id = mem_dto.member_id;

        await bookings_lock.WaitAsync();
        try {
            if (unique_keys.TryGetValue(unique_key, out BookingResult unique_value)) {
                if (unique_value.tag == BookingTag.Booked)
                    return Results.Ok(unique_value.booking);
                else
                    return Results.Ok(unique_value.waitlisted);
            }

            (BookClassResults res, Booking? new_booking) result;
            
            result = await BookingHelper.BookClass(class_id, member_id,db);

            switch (result.res) {
            case BookClassResults.MemberNotFound:
                return Results.NotFound(NewErr("member_not_found", "Member doesn't exist")); 
            case BookClassResults.ClassNotFound:
                return Results.NotFound(NewErr("class_not_found", "Class doesn't exist")); 
            case BookClassResults.AlreadyBooked:
                return Results.Conflict(NewErr("already_booked", "Member is already booked to this class"));
            case BookClassResults.MembershipExpired:
                return Results.Json(NewErr("membership_inactive", "Membership is expired"), statusCode: 403);
            case BookClassResults.BookingSucceeded:
                BookingDto bookingdto = result.new_booking.ToDto();
                unique_keys[unique_key] = new(bookingdto);
                return Results.Created(route, bookingdto);
            case BookClassResults.BookingWaitlisted:
                WaitListedDto waitlistdto = new WaitListedDto(result.new_booking.ID(), result.new_booking.status, db.GetWaitlistPosition(class_id));
                unique_keys[unique_key] = new(waitlistdto);
                return Results.Created(route, waitlistdto);
            }
        }
        finally {
            bookings_lock.Release();
        }

        return Results.Conflict("Unreachable");
    }

    static async Task<IResult> DeleteBooking(string str_id, AppDbContext db)
    {
        if (!Int32.TryParse(str_id, out int id))
            return Results.BadRequest(NewErr("invalid_request", "Booking key must be an integer"));

        (CancelBookingResults res, Booking? promoted) result;

        await bookings_lock.WaitAsync();
        try {
            result = await BookingHelper.CancelBooking(id, db);
        } 
        finally {
            bookings_lock.Release();
        }

        switch (result.res) {
        case CancelBookingResults.BookingNotFound:
            return Results.NotFound(NewErr("booking_not_found", "Booking does not exist"));
        case CancelBookingResults.AlreadyCancelled:
            return Results.Conflict(NewErr("already_cancelled", "Booking already cancelled"));
        case CancelBookingResults.Cancelled:
            BookingDeleteDto dto = new(id.ToString(), Booking.StatusCancelled, result.promoted?.ID());
            return Results.Ok(dto);
        }

        return Results.Conflict("Unreachable");
    }

    static async Task<IResult> GetBooking(string str_id, AppDbContext db)
    {
        if (!Int32.TryParse(str_id, out int id))
            return Results.BadRequest(NewErr("invalid_request", "Booking key must be an integer"));

        Booking? booking = await db.bookings.FindAsync(id);
        if (booking is null)
            return Results.NotFound(NewErr("booking_not_found", "Booking does not exist"));
        return Results.Ok(BookingHelper.GetBooking(booking, db));
    }

    static void MapMemberFunctions(RouteGroupBuilder members_group)
    {
        members_group.MapGet("/", 
            (AppDbContext db) => GetMembers(db));
        members_group.MapGet("/{id}", 
            (string id, AppDbContext db) => GetMemberById(id, db));
        members_group.MapPost("/", 
            (MemberDto m, AppDbContext db) => CreateMember(m, db));
        members_group.MapPatch("/{id}", 
            (string id, MemberPatchDto m, AppDbContext db) => UpdateMember(id, m, db));
    }

    static void MapClassFunctions(RouteGroupBuilder class_group)
    {
        class_group.MapGet("/", (AppDbContext db) => GetAllClasses(db));
        class_group.MapGet("/{class_id}", (string class_id, AppDbContext db) => GetClass(class_id, db));
        class_group.MapPost("/", (ClassDto cls, AppDbContext db) => CreateClass(cls, db));
        class_group.MapPost("/{class_id}/bookings", 
            (HttpRequest req, string class_id, MemberKeyDto mem_dto, AppDbContext db) => 
                BookClass(req.Headers, class_id, mem_dto, db));
    }

    static void MapBookingFunctions(RouteGroupBuilder bookings_group)
    {
        bookings_group.MapGet("/{booking_id}",
            (string booking_id, AppDbContext db) => GetBooking(booking_id, db));
        bookings_group.MapDelete("/{booking_id}", 
            (string booking_id, AppDbContext db) => DeleteBooking(booking_id, db));
    }

    public static void MapEndPoints(this WebApplication app)
    {
        var members_group = app.MapGroup("members");
        var class_group = app.MapGroup("classes");
        var bookings_group = app.MapGroup("bookings");

        app.MapGet("/", () => "Hello World!");
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapPost("/admin/reset", (AppDbContext db) => Reset(db));
        MapMemberFunctions(members_group);
        MapClassFunctions(class_group);
        MapBookingFunctions(bookings_group);
    }
}