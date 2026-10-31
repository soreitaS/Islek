namespace Islek.Web.Components;

// Same trusted SVG paths as the existing UI icon set.
internal static class IconPaths
{
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        ["home"] = "<path d=\"m3 10 9-7 9 7v10a1 1 0 0 1-1 1h-5v-7H9v7H4a1 1 0 0 1-1-1z\"/>",
        ["box"] = "<path d=\"m12 3 9 5v8l-9 5-9-5V8zM3 8l9 5 9-5M12 13v8M7.5 5.5l9 5\"/>",
        ["users"] = "<circle cx=\"9\" cy=\"8\" r=\"3\"/><path d=\"M3 21v-2a6 6 0 0 1 12 0v2M16 5a3 3 0 0 1 0 6M18 15a5 5 0 0 1 3 4v2\"/>",
        ["contacts"] = "<rect x=\"5\" y=\"3\" width=\"15\" height=\"18\" rx=\"2\"/><path d=\"M3 7h4M3 12h4M3 17h4\"/><circle cx=\"13\" cy=\"9\" r=\"2\"/><path d=\"M9 17a4 4 0 0 1 8 0\"/>",
        ["plus"] = "<path d=\"M12 5v14M5 12h14\"/>",
        ["arrow"] = "<path d=\"M5 12h14m-5-5 5 5-5 5\"/>",
        ["chevron"] = "<path d=\"m8 10 4 4 4-4\"/>",
        ["close"] = "<path d=\"m6 6 12 12M6 18 18 6\"/>",
        ["search"] = "<circle cx=\"10.5\" cy=\"10.5\" r=\"6.5\"/><path d=\"m16 16 5 5\"/>",
        ["check"] = "<path d=\"m5 12 4 4L19 6\"/>",
        ["logout"] = "<path d=\"M9 4H5a1 1 0 0 0-1 1v14a1 1 0 0 0 1 1h4M14 8l4 4-4 4M8 12h12\"/>",
        ["shop"] = "<path d=\"M4 10v10h16V10M3 10l2-7h14l2 7M3 10a3 3 0 0 0 6 0 3 3 0 0 0 6 0 3 3 0 0 0 6 0M9 20v-6h6v6\"/>",
        ["mail"] = "<rect x=\"3\" y=\"5\" width=\"18\" height=\"14\" rx=\"2\"/><path d=\"m3 6 9 7 9-7\"/>",
        ["lock"] = "<rect x=\"5\" y=\"10\" width=\"14\" height=\"11\" rx=\"2\"/><path d=\"M8 10V7a4 4 0 0 1 8 0v3M12 14v3\"/>",
        ["eye"] = "<path d=\"M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12z\"/><circle cx=\"12\" cy=\"12\" r=\"3\"/>",
        ["copy"] = "<rect x=\"8\" y=\"8\" width=\"12\" height=\"13\" rx=\"2\"/><path d=\"M16 8V3H3v13h5\"/>",
        ["refresh"] = "<path d=\"M20 7v5h-5M4 17v-5h5M5.2 7a8 8 0 0 1 13-2L20 8M4 16l1.8 3a8 8 0 0 0 13-2\"/>",
        ["shield"] = "<path d=\"m12 3 8 3v6c0 5-8 9-8 9s-8-4-8-9V6zM8 12l3 3 5-6\"/>",
        ["receipt"] = "<path d=\"M5 3v18l3-2 4 2 4-2 3 2V3zM9 8h6M9 12h6M9 16h3\"/>",
        ["person"] = "<circle cx=\"12\" cy=\"8\" r=\"4\"/><path d=\"M4 21v-2a8 8 0 0 1 16 0v2\"/>",
        ["truck"] = "<path d=\"M3 5h12v12H3zM15 9h4l3 4v4h-7\"/><circle cx=\"7\" cy=\"18\" r=\"2\"/><circle cx=\"18\" cy=\"18\" r=\"2\"/>",
        ["alert"] = "<path d=\"m12 3 10 18H2zM12 9v5M12 17h.01\"/>",
        ["spark"] = "<path d=\"m12 3 2.5 6.5L21 12l-6.5 2.5L12 21l-2.5-6.5L3 12l6.5-2.5z\"/>",
        ["menu"] = "<path d=\"M4 6h16M4 12h16M4 18h16\"/>",
    };
}
