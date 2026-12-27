using JediEdit.Models.Fa;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class PowerEstimateTests
{
    private const string CustomBuildDoc =
        "ClassInfo\r\n{\r\n" +
        "\tisCustomBuild\t\t1\r\n" +
        "\tmbPoints\t\t\t20\r\n" +
        "\thasCustomSpec\t\t1\r\n" +
        "\tc_att_skill_0\t\tMB_ATT_PISTOL\r\n" +
        "\tc_att_ranks_0\t\t0,4,10\r\n" +
        "\tc_att_skill_1\t\tMB_ATT_BLASTER\r\n" +
        "\tc_att_ranks_1\t\t2,2\r\n" +
        "\tc_att_skill_2\t\t-1\r\n" +
        "\tc_att_ranks_2\t\t-1\r\n" +
        "}\r\n";

    [Fact]
    public void Budget_SumsMaxSpend_AcrossSlots()
    {
        var budget = PowerEstimate.ComputeBudget(FaParser.Parse(CustomBuildDoc));

        Assert.True(budget.IsCustomBuild);
        Assert.Equal(20, budget.PointsTotal);
        // Slot 0: 0+4+10 = 14, slot 1: 2+2 = 4, slot 2: header (-1) → 0.
        Assert.Equal(18, budget.PointsSpent);
        Assert.Equal(2, budget.SlotsUsed);
        Assert.Equal(2, budget.PointsRemaining);
    }

    [Fact]
    public void Budget_MultiArchetype_Uses45Slots()
    {
        const string doc =
            "ClassInfo\r\n{\r\n" +
            "\tisCustomBuild\t\t1\r\n" +
            "\tmbPoints\t\t\t30\r\n" +
            "\thasCustomSpec\t\t2\r\n" +
            "\tc_att_skill_15\t\tMB_ATT_FUEL\r\n" +
            "\tc_att_ranks_15\t\t5\r\n" +
            "}\r\n";

        var budget = PowerEstimate.ComputeBudget(FaParser.Parse(doc));
        Assert.Equal(30, budget.PointsTotal);
        Assert.Equal(5, budget.PointsSpent);
        Assert.Equal(1, budget.SlotsUsed);
    }

    [Fact]
    public void Budget_NonCustomBuild_IsFlagged()
    {
        const string doc = "ClassInfo\r\n{\r\n\tmaxhealth\t\t115\r\n}\r\n";
        var budget = PowerEstimate.ComputeBudget(FaParser.Parse(doc));
        Assert.False(budget.IsCustomBuild);
        Assert.Equal(0, budget.PointsTotal);
        Assert.Equal(0, budget.SlotsUsed);
    }

    // Every price is worked out by hand from the lines given.
    [Theory]
    [InlineData("zero-cost and owned ranks", 0, 1, "c_att_0 \"MB_ATT_PISTOL|Arc|-1,0,0|Free\"")]
    [InlineData("at most three ranks", 7, 1, "c_att_0 \"MB_ATT_PISTOL|Arc|1,2,4,50|\"")]
    [InlineData("malformed and out of range", 9, 1, "c_att_0 \"MB_ATT_PISTOL|Arc|x,9,128|\"")]
    [InlineData("no costs", 0, 1, "c_att_skill_0 MB_ATT_PISTOL")]
    [InlineData("gaps between slots", 11, 2, "c_att_0 \"MB_ATT_PISTOL|Arc|5\"", "c_att_skill_9 MB_ATT_BLASTER", "c_att_ranks_9 \"2,4\"")]
    [InlineData("compact line wins", 5, 1, "c_att_0 \"MB_ATT_PISTOL|Arc|5\"", "c_att_skill_0 MB_ATT_BLASTER", "c_att_ranks_0 60")]
    [InlineData("first of equal keys", 5, 1, "c_att_0 \"MB_ATT_PISTOL|Arc|5\"", "C_ATT_0 \"MB_ATT_PISTOL|Arc|60\"")]
    [InlineData("empty skill", 0, 0, "c_att_skill_0 MB_ATT_INVALID", "c_att_ranks_0 60")]
    [InlineData("exclusive pair", 9, 3, "c_att_0 \"MB_ATT_PISTOL|A|4\"", "c_att_3 \"MB_ATT_BLASTER|B|5\"", "c_att_5 \"MB_ATT_ARMOUR|C|3\"", "c_att_exclusive \"3,5\"")]
    // 0 excludes 1 and 2, which can go together: 4 + 4 beats 7.
    [InlineData("overlapping groups", 8, 3, "c_att_0 \"MB_ATT_PISTOL|A|7\"", "c_att_1 \"MB_ATT_BLASTER|B|4\"", "c_att_2 \"MB_ATT_ARMOUR|C|4\"", "c_att_exclusive \"0,1|0,2\"")]
    [InlineData("broken group", 9, 2, "c_att_0 \"MB_ATT_PISTOL|A|4\"", "c_att_1 \"MB_ATT_BLASTER|B|5\"", "c_att_exclusive \"0,99|x|\"")]
    [InlineData("slot of a hidden page", 4, 1, "c_att_0 \"MB_ATT_PISTOL|A|4\"", "c_att_15 \"MB_ATT_BLASTER|B|5\"")]
    [InlineData("three pages", 15, 3, "hasCustomSpec 3", "c_att_0 \"MB_ATT_PISTOL|A|4\"", "c_att_15 \"MB_ATT_BLASTER|B|5\"", "c_att_30 \"MB_ATT_ARMOUR|C|6\"")]
    [InlineData("one page only", 6, 3, "hasCustomSpec 3", "isOnlyOneSpec 1", "c_att_0 \"MB_ATT_PISTOL|A|4\"", "c_att_15 \"MB_ATT_BLASTER|B|5\"", "c_att_30 \"MB_ATT_ARMOUR|C|6\"")]
    public void Budget_PricesTheMostExpensiveAllowedSelection(string rule, int spent, int slots, params string[] lines)
    {
        string input = $"ClassInfo\n{{\nisCustomBuild 1\nmbPoints 6\n{string.Join('\n', lines)}\n}}\n";
        var document = FaParser.Parse(input);
        Assert.True(new PowerEstimate.BudgetResult(6, spent, slots, true) == PowerEstimate.ComputeBudget(document),
            $"{rule}: {PowerEstimate.ComputeBudget(document)}");
        Assert.Equal(6 - spent, PowerEstimate.ComputeBudget(document).PointsRemaining);
        Assert.Equal(input, document.Serialize());
    }

    [Fact]
    public void Heuristic_StrongerLoadout_ScoresHigher()
    {
        const string weak =
            "ClassInfo\r\n{\r\n\tname \"weak\"\r\n\tmaxhealth 50\r\n\tmaxarmor 0\r\n\tweapons WP_MELEE\r\n}\r\n";
        const string strong =
            "ClassInfo\r\n{\r\n\tname \"strong\"\r\n\tmaxhealth 200\r\n\tmaxarmor 150\r\n\tforcepool 100\r\n" +
            "\tweapons WP_SABER|WP_BLASTER|WP_REPEATER\r\n" +
            "\tforcepowers FP_LEVITATION,3|FP_PUSH,3\r\n" +
            "\tattributes MB_ATT_PISTOL,3\r\n" +
            "\tAPmultiplier 1.5\r\n}\r\n";

        int weakScore = PowerEstimate.ComputeHeuristicScore(FaParser.Parse(weak));
        int strongScore = PowerEstimate.ComputeHeuristicScore(FaParser.Parse(strong));

        Assert.True(strongScore > weakScore * 2, $"strong={strongScore}, weak={weakScore}");
    }
}
