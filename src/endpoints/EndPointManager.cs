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

namespace PulseGym.src.endpoints;

public static class EndPointManager
{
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

    public static void MapEndPoints(this WebApplication app)
    {
        var members_group = app.MapGroup("members");

        app.MapGet("/", () => "Hello World!");
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapPost("/admin/reset", (AppDbContext db) => Reset(db));
        members_group.MapGet("/", 
            (AppDbContext db) => GetMembers(db));
        members_group.MapGet("/{id}", 
            (string id, AppDbContext db) => GetMemberById(id, db));
        members_group.MapPost("/", 
            (MemberDto m, AppDbContext db) => CreateMember(m, db));
        members_group.MapPatch("/{id}", 
            (string id, MemberPatchDto m, AppDbContext db) => UpdateMember(id, m, db));
    }
}