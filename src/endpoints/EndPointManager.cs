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

namespace PulseGym.src.endpoints;

public static class EndPointManager
{
    private static HashSet<string> unique_keys = new();

    record Error(
        ErrorDto error
    );
    static Error NewErr(string code, string message)
    {
        return new Error(
            new ErrorDto(code, message)
        );
    }    

    static IResult Reset(AppDbContext db)
    {
        db.members.ExecuteDelete();
        db.classes.ExecuteDelete();
        db.bookings.ExecuteDelete();
        db.SaveChanges();

        return Results.NoContent();
    }

    static IResult GetMembers(AppDbContext db)
    {
        return Results.Ok(db.members);
    }

    static IResult GetMemberById(string id, AppDbContext db)
    {
        return Results.Ok(db.members.Find(id));
    }

    static IResult CreateMember(MemberDto mem_dto, AppDbContext db)
    {
        if (db.members.Find(mem_dto.id) is not null) {
            return Results.Conflict(NewErr("member_exists",
                $"member {mem_dto.id} already exists"));
        }
        Member? member = Member.Construct(mem_dto);
        if (member is null) {
            return Results.BadRequest(NewErr("invalid_request", "Missing or invalid input"));
        }
        db.members.Add(member);
        db.SaveChanges();
        return Results.Created("members", mem_dto);
    }

    static IResult UpdateMember(string id, MemberPatchDto patches, AppDbContext db)
    {
        Member? m = db.members.Find(id);
        if (m is null) {
            return Results.NotFound();
        }
        if (patches.membership_expires_at.ToISOUtcDateTime() is null) {
            return Results.BadRequest(NewErr("invalid_request", "Invalid time format"));
        }
        m.membership_expires_at = patches.membership_expires_at;
        db.SaveChanges();
        return Results.Ok(new MemberDto(m.id, m.name, m.membership_expires_at));
   }

    static IResult CreateClass(ClassDto cls, AppDbContext db)
    {
        if (db.classes.Find(cls.id) is not null) {
            return Results.Conflict(NewErr("class_exists",
                $"class {cls.id} already exists"));
        }
        Class? new_class = Class.Construct(cls);
        if (new_class is null) {
            return Results.BadRequest(NewErr("invalid_request", "Missing or invalid input"));
        }
        db.classes.Add(new_class);
        db.SaveChanges();
        return Results.Created("classes", cls);
    }

    static IResult GetAllClasses(AppDbContext db)
    {
        return Results.Ok(db.classes);
    }

    static IResult BookClass(IHeaderDictionary header, string class_id, MemberKeyDto mem_dto, AppDbContext db)
    {
        if (!header.TryGetValue("Idempotency-Key", out var unique_key))
            return Results.BadRequest(NewErr("invalid_request", "Missing Idempotency-Key or bad body"));

        string route = $"classes/{class_id}/bookings";
        string mem_id = mem_dto.member_id;
        Booking? old_booking = db.bookings.FirstOrDefault(b => b.ClassId == class_id && b.MemberId == mem_id);

        if (!unique_keys.Add(unique_key) && old_booking is not null)
            return Results.Ok(old_booking.ToDto());
        else if (old_booking is not null)
            return Results.Conflict(NewErr("already_booked", "Member is already booked to this class"));

        Member? mem = db.members.Find(mem_id);
        if (mem is null)
            return Results.NotFound(NewErr("member_not_found", "Member doesn't exist")); 
        Class? cls = db.classes.Find(class_id);
        if (cls is null)
            return Results.NotFound(NewErr("class_not_found", "Class doesn't exist")); 

        if (!mem.IsMembershipActive())
            return Results.Json(NewErr("membership_inactive", "Membership is expired"), statusCode: 403);

        Booking new_booking = new(mem, cls);
        IResult result;

        if (cls.booked_count < cls.capacity) {
            cls.IncrementBookedCount();
            new_booking.SetBooked();
            db.bookings.Add(new_booking);
            result = Results.Created(route, new_booking.ToDto());
        }
        else {
            new_booking.SetWaitlisted();
            db.Add(new_booking);
            int waitlisted_count = db.bookings.
                Where(b => b.ClassId == class_id && b.status == Booking.StatusWaitlisted).
                ToList().Count;
            WaitListedDto waitdto = new(new_booking.status, waitlisted_count);
            result = Results.Created(route, waitdto);
        }

        db.SaveChanges();
        return result; 
    }

    static IResult DeleteBooking(int id, AppDbContext db)
    {
        Booking? booking = db.bookings.Find(id);
        if (booking is null)
            return Results.NotFound(NewErr("booking_not_found", "Booking does not exist"));
        if (booking.IsCancelled())
            return Results.Conflict(NewErr("already_cancelled", "Booking already cancelled"));
        Booking? promoted = null;
        if (booking.IsBooked()) {
            booking.SetCancelled();
            var expired_members = db.members
                .ToList()
                .Where(m => !m.IsMembershipActive())
                .Select(m => m.id)
                .ToHashSet();
            var grouped = db.bookings
                .Where(b => b.ClassId == booking.ClassId && b.status == Booking.StatusWaitlisted)
                .OrderBy(b => b.id)
                .ToList()
                .ToLookup(b => !expired_members.Contains(b.MemberId));
            promoted = grouped[true].FirstOrDefault();
            if (promoted is null)
                db.classes.Find(booking.ClassId)?.DecrementBookedCount();
            foreach (var b in grouped[false]) {
                b.SetSkipped();
            }
        }
        promoted?.SetBooked();
        db.SaveChanges();
        BookingDeleteDto dto = new(booking.ID(), booking.status, promoted?.ID());
        return Results.Ok(dto);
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
        class_group.MapPost("/", (ClassDto cls, AppDbContext db) => CreateClass(cls, db));
        class_group.MapPost("/{class_id}/bookings", 
            (HttpRequest req, string class_id, MemberKeyDto mem_dto, AppDbContext db) => 
                BookClass(req.Headers, class_id, mem_dto, db));
    }

    public static void MapEndPoints(this WebApplication app)
    {
        var members_group = app.MapGroup("members");
        var class_group = app.MapGroup("classes");
        var bookings_group = app.MapGroup("bookings");

        app.MapGet("/", () => "Hello World!");
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapPost("/admin/reset", (AppDbContext db) => Reset(db));
        bookings_group.MapDelete("/{booking_id}", 
            (int booking_id, AppDbContext db) => DeleteBooking(booking_id, db));
        MapMemberFunctions(members_group);
        MapClassFunctions(class_group);
    }
}