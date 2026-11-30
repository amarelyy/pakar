namespace Pakar.Web.Components.Admin;

/// <summary>One administration page. Icon is the inner markup of a 24 x 24 outline SVG; Tone is a theme color name.</summary>
public sealed record AdminPage(string Href, string Title, string Description, string Tone, string Icon);

/// <summary>The administration pages, listed once for the sidebar and the admin home.</summary>
public static class AdminMenu
{
    public static IReadOnlyList<AdminPage> Pages { get; } =
    [
        new("admin/zones", "Zones and manual status", "Create zones, set capacity and enter free spaces by hand.", "brand",
            "<path d=\"M12 21s-7-6.2-7-11a7 7 0 0 1 14 0c0 4.8-7 11-7 11z\"/><circle cx=\"12\" cy=\"10\" r=\"2.5\"/>"),
        new("admin/reports", "Parking reports", "Review reports from drivers and resolve or dismiss them.", "brand",
            "<path d=\"M4 4h16v12H8l-4 4z\"/><path d=\"M9 9h6M9 12h4\"/>"),
        new("admin/analytics", "Parking analytics", "Review historical occupancy and busy hours.", "brand",
            "<path d=\"M4 19h16M7 15v-4m5 4V7m5 8v-6\"/>"),
        new("admin/cameras", "Video sources", "Link a camera or recording to each parking zone.", "sky",
            "<rect x=\"3\" y=\"6\" width=\"13\" height=\"12\" rx=\"2\"/><path d=\"m16 10 5-3v10l-5-3\"/>"),
        new("admin/video-monitor", "Video monitor", "Watch the recordings for every zone side by side.", "sky",
            "<rect x=\"3\" y=\"4\" width=\"18\" height=\"13\" rx=\"2\"/><path d=\"M8 21h8M12 17v4\"/>"),
        new("admin/polygons", "Slot polygon editor", "Draw the parking space outlines on each video.", "sky",
            "<path d=\"M4 7 12 3l8 4v10l-8 4-8-4z\"/><circle cx=\"12\" cy=\"12\" r=\"1.5\"/>"),
        new("admin/feeder", "Browser feeder", "Run detection in this browser and send the results.", "sky",
            "<path d=\"M13 2 4 14h7l-1 8 9-12h-7z\"/>"),
        new("admin/users", "Users", "See accounts and set a new password for a user.", "ink",
            "<circle cx=\"9\" cy=\"8\" r=\"3.5\"/><path d=\"M2.5 20a6.5 6.5 0 0 1 13 0\"/><path d=\"M16 4.5a3.5 3.5 0 0 1 0 7M18 14.5a6.5 6.5 0 0 1 3.5 5.5\"/>"),
    ];
}
