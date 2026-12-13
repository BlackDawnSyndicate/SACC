using Sacc.Core;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class CustomCommandTests
{
    private const string Spawn = "#SpawnZombie {enemytype} {quantity} Location \"{targetcoords}\"";

    [Fact]
    public void Placeholders_are_distinct_in_template_order()
    {
        Assert.Equal(new[] { "enemytype", "quantity", "targetcoords" }, CustomCommands.PlaceholdersIn(Spawn));
        Assert.Equal(new[] { "x" }, CustomCommands.PlaceholdersIn("#Teleport {x} {x}"));
    }

    [Fact]
    public void ParamsFor_makes_one_parameter_per_placeholder_and_keeps_existing_settings()
    {
        var existing = new[] { new ParamDef { Name = "quantity", Kind = ParamKind.Integer, Default = "5" } };
        var ps = CustomCommands.ParamsFor(Spawn, existing);

        Assert.Equal(3, ps.Count);
        Assert.Equal(ParamKind.Integer, ps[1].Kind);
        Assert.Equal("5", ps[1].Default);
        Assert.Equal(ParamKind.Text, ps[0].Kind);
    }

    [Fact]
    public void Validate_flags_a_placeholder_without_a_parameter_and_a_missing_name()
    {
        var errors = CustomCommands.Validate("", Spawn, new[] { new ParamDef { Name = "quantity" } });

        Assert.Contains(errors, e => e.Contains("name"));
        Assert.Contains(errors, e => e.Contains("{enemytype}"));
        Assert.Contains(errors, e => e.Contains("{targetcoords}"));
    }

    [Fact]
    public void NewId_is_a_slug_and_never_collides()
    {
        Assert.Equal("custom-zombie-wave", CustomCommands.NewId("Zombie Wave!", Array.Empty<string>()));
        Assert.Equal("custom-zombie-wave-2",
            CustomCommands.NewId("Zombie Wave", new[] { "custom-zombie-wave" }));
    }

    [Fact]
    public void Custom_command_renders_its_example_line()
    {
        var parameters = CustomCommands.ParamsFor(Spawn, Array.Empty<ParamDef>());
        parameters[0].Kind = ParamKind.Text;
        parameters[1].Kind = ParamKind.Integer;
        parameters[2].Kind = ParamKind.Message;

        var def = CustomCommands.Build("custom-spawn", "Spawn zombies", Spawn, "", false, parameters);
        var r = TemplateRenderer.Render(def, new Dictionary<string, string?>
        {
            ["enemytype"] = "ZombieWalker",
            ["quantity"] = "5",
            ["targetcoords"] = "1200 -3400 90",
        });

        Assert.True(r.Ok, string.Join("; ", r.Errors));
        Assert.Equal("#SpawnZombie ZombieWalker 5 Location \"1200 -3400 90\"", r.Text);
    }

    [Fact]
    public void Saved_custom_commands_load_back_in_the_custom_category()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sacc-custom-{Guid.NewGuid():N}.json");
        try
        {
            var def = CustomCommands.Build("custom-announce-all", "Announce all", "#Announce {message}", "Shout.",
                                           true, CustomCommands.ParamsFor("#Announce {message}", Array.Empty<ParamDef>()));
            CustomCommands.Save(path, new[] { def });

            var loaded = Assert.Single(CustomCommands.Load(path));
            Assert.Equal("custom-announce-all", loaded.Id);
            Assert.Equal(CustomCommands.Category, loaded.Category);
            Assert.True(loaded.Dangerous);
            Assert.Equal("message", Assert.Single(loaded.Params).Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Coordinate_sources_must_be_messages()
    {
        var bad = new[] { new ParamDef { Name = "mycoords", Kind = ParamKind.Text, Source = ParamSource.MyLocation } };
        Assert.Contains(CustomCommands.Validate("Teleport", "#Teleport {mycoords}", bad), e => e.Contains("{mycoords}"));

        var good = new[] { new ParamDef { Name = "mycoords", Kind = ParamKind.Message, Source = ParamSource.MyLocation } };
        Assert.Empty(CustomCommands.Validate("Teleport", "#Teleport {mycoords}", good));
    }

    [Fact]
    public void Coords_are_plain_numbers_with_dot_decimals()
    {
        Assert.Equal("1200 -3400.5 90", CustomCommands.Coords(new Vec3(1200, -3400.5, 90)));
    }

    [Fact]
    public void Build_keeps_the_fill_source_and_renders_from_it()
    {
        const string line = "#Teleport {mycoords} {targetcoords}";
        var ps = CustomCommands.ParamsFor(line, Array.Empty<ParamDef>());
        ps[0].Source = ParamSource.MyLocation; ps[0].Kind = ParamKind.Message;
        ps[1].Source = ParamSource.Target; ps[1].Kind = ParamKind.Message;

        var def = CustomCommands.Build("custom-tp", "Teleport between", line, "", false, ps);
        Assert.Equal(ParamSource.Target, def.Params[1].Source);

        var r = TemplateRenderer.Render(def, new Dictionary<string, string?>
        {
            ["mycoords"] = CustomCommands.Coords(new Vec3(10, 20, 30)),
            ["targetcoords"] = CustomCommands.Coords(new Vec3(-5, 0, 2.25)),
        });
        Assert.True(r.Ok, string.Join("; ", r.Errors));
        Assert.Equal("#Teleport 10 20 30 -5 0 2.25", r.Text);
    }

    [Fact]
    public void Missing_file_loads_no_custom_commands()
    {
        Assert.Empty(CustomCommands.Load(Path.Combine(Path.GetTempPath(), $"nope-{Guid.NewGuid():N}.json")));
    }
}
