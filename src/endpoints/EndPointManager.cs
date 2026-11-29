using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PulseGym.src.dtos;

namespace PulseGym.src.endpoints;

public static class EndPointManager
{
    public static void MapEndPoints(this WebApplication app)
    {
        List<MemberDto> members = [
            new("m-001", "man", "20240260"),
            new("m-002", "woman", "20240260"),
            new("m-003", "mickeymouse", "20240260"),
        ];

        var members_group = app.MapGroup("members");

        app.MapGet("/", () => "Hello World!");
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        members_group.MapGet("/", () => members);
        members_group.MapGet("/{id}", (string id) =>
        {
            return members.FindAll(m => m.id == id);
        });
        members_group.MapPost("/", (MemberDto m) =>
        {
            members.Add(m);
            return Results.Created("members", m);
        });
        members_group.MapPatch("/{id}", (string id, MemberPatchDto m) =>
        {
            var index = members.FindIndex(m => m.id == id);
            MemberDto patched_member = new(id, members[index].name, m.membership_expires_at);
            members[index] = patched_member;
            return Results.Ok(patched_member);
        });

    }
}