using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Report;
using static Neapnote.Core.Tests.Report.ReportTestData;

namespace Neapnote.Core.Tests.Report;

public class ReportBuilderTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    [Fact]
    public void The_request_knows_its_period_and_what_it_reads()
    {
        var request = new ReportRequest(90, Without(ModuleId.Sleep), IncludeHints: true, IncludeNotes: false);

        Assert.True(request.IsValid);
        Assert.False((request with { Days = 60 }).IsValid);
        Assert.Equal(D(8, 17), request.FirstDay(Today));
        // Crashes are always read on their own, notes only as free text with the option.
        Assert.DoesNotContain(ModuleId.Crash, request.ModulesToLoad());
        Assert.DoesNotContain(ModuleId.Note, request.ModulesToLoad());
        Assert.DoesNotContain(ModuleId.Sleep, request.ModulesToLoad());
        Assert.Contains(ModuleId.Note, (request with { IncludeNotes = true }).ModulesToLoad());
    }

    [Fact]
    public void The_figures_count_the_period_only()
    {
        var data = new ReportTestData()
            .Add(D(11, 1), new EnergyPayload { Overall = 2 })
            .Add(D(11, 2), new EnergyPayload { Overall = 3 })
            .Add(D(11, 2), new EnergyPayload { Overall = 5 }, hour: 21) // the later one of the day counts
            .Add(D(11, 3), new SleepPayload { Quality = 2 })
            .Add(D(11, 4), new NotePayload { Text = "only a note" }) // a note alone does not make a recorded day
            .Add(D(11, 5), new EnergyPayload()) // empty
            .Add(D(10, 1), new EnergyPayload { Overall = 1 }) // before the period
            .Add(D(11, 6), new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 4 }] })
            .Crash(D(10, 30), D(11, 2)) // began before the period, reaches into it
            .Crash(D(11, 13), null); // still running

        var figures = ReportBuilder.Figures(data.Window(D(11, 1), Today), All, Now, Utc);

        Assert.Equal(14, figures.Days);
        Assert.Equal(4, figures.RecordedDays); // 1, 2, 3 and 6 November
        Assert.Equal(2, figures.Crashes);
        Assert.Equal(4, figures.CrashDays); // 1–2 and 13–14 November
        Assert.Equal(3.5, figures.MeanOverall); // 2 and 5
        Assert.Equal(1, figures.PainDays);
    }

    [Fact]
    public void Figures_of_modules_left_out_are_null_and_their_days_do_not_count()
    {
        var data = new ReportTestData()
            .Add(D(11, 1), new EnergyPayload { Overall = 2 })
            .Add(D(11, 2), new PainPayload { Regions = [new PainRegion { RegionId = "head" }] });

        var figures = ReportBuilder.Figures(data.Window(D(11, 1), Today), Without(ModuleId.Energy, ModuleId.Pain), Now, Utc);

        Assert.Null(figures.MeanOverall);
        Assert.Null(figures.PainDays);
        Assert.Equal(0, figures.RecordedDays);
    }

    [Fact]
    public void The_pain_summary_counts_days_per_region_and_averages_the_rated_ones()
    {
        var data = new ReportTestData()
            .Add(D(11, 1), new PainPayload { Regions = [new PainRegion { RegionId = "neck", Intensity = 4 }, new PainRegion { RegionId = "head", Intensity = 6 }] })
            .Add(D(11, 2), new PainPayload { Regions = [new PainRegion { RegionId = "neck" }] })
            .Add(D(11, 3), new PainPayload { Regions = [new PainRegion { RegionId = "neck", Intensity = 9 }] })
            .Add(D(11, 3), new PainPayload { Regions = [new PainRegion { RegionId = "neck", Intensity = 8 }] }, hour: 22)
            .Add(D(11, 4), new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 2 }] });

        var pain = ReportBuilder.Pain(data.Window(D(11, 1), Today), All);

        Assert.Equal(["neck", "head"], pain.Select(p => p.RegionId));
        Assert.Equal(3, pain[0].Days);
        Assert.Equal(6, pain[0].MeanIntensity); // 4 and 8; the unrated day counts as a day, not in the mean
        Assert.Equal(2, pain[1].Days);
        Assert.Equal(4, pain[1].MeanIntensity);
        Assert.Empty(ReportBuilder.Pain(data.Window(D(11, 1), Today), Without(ModuleId.Pain)));
    }

    [Fact]
    public void Ties_in_the_pain_summary_follow_the_body_regions()
    {
        var data = new ReportTestData()
            .Add(D(11, 1), new PainPayload { Regions = [new PainRegion { RegionId = "neck" }, new PainRegion { RegionId = "head" }] });

        var pain = ReportBuilder.Pain(data.Window(D(11, 1), Today), All);

        var order = BodyRegions.All.Select(r => r.Id).ToList();
        Assert.Equal(pain.Select(p => p.RegionId).OrderBy(order.IndexOf), pain.Select(p => p.RegionId));
    }

    [Fact]
    public void Notes_list_the_free_text_by_day()
    {
        var data = new ReportTestData()
            .Add(D(11, 3), new NotePayload { Text = "  Visitors in the evening. " })
            .Add(D(11, 4), new NotePayload { Text = "   " })
            .Add(D(11, 5), new MedicationPayload { Items = [new MedicationItem { TagId = "b", DoseNote = "half" }, new MedicationItem { TagId = "a", DoseNote = "evening" }, new MedicationItem { TagId = "c" }] })
            .Crash(D(10, 30), D(11, 2), trigger: "Long appointment") // began before the period: listed on its first day
            .Crash(D(11, 3), D(11, 3), trigger: "Shopping")
            .Crash(D(11, 8), D(11, 8));

        var notes = ReportBuilder.Notes(data.Window(D(11, 1), Today), All, Now, Utc);

        Assert.Equal(
        [
            new ReportNote(D(10, 30), ReportNoteKind.BeforeCrash, "Long appointment"),
            new ReportNote(D(11, 3), ReportNoteKind.Note, "Visitors in the evening."),
            new ReportNote(D(11, 3), ReportNoteKind.BeforeCrash, "Shopping"),
            new ReportNote(D(11, 5), ReportNoteKind.DoseNote, "evening", "a"),
            new ReportNote(D(11, 5), ReportNoteKind.DoseNote, "half", "b"),
        ], notes);
    }

    [Fact]
    public void Dose_notes_need_the_medication_module()
    {
        var data = new ReportTestData()
            .Add(D(11, 5), new MedicationPayload { Items = [new MedicationItem { TagId = "a", DoseNote = "evening" }] });

        Assert.Empty(ReportBuilder.Notes(data.Window(D(11, 1), Today), Without(ModuleId.Medication), Now, Utc));
    }

    [Fact]
    public void Hints_leave_out_hidden_features_and_modules_outside_the_report()
    {
        var sleep = Feature("sleep.quality", ModuleId.Sleep);
        var strain = Feature("strain.overall", ModuleId.Strain);
        var coffee = Feature("nutrition.tags:coffee", ModuleId.Nutrition, continuous: false);
        var pulse = Feature("hc.restingHeartRate", null);
        var hints = new[] { Hint(sleep, strain), Hint(strain), Hint(coffee), Hint(pulse), Hint(sleep) };

        var shown = ReportBuilder.Hints(hints, new HashSet<string> { "nutrition.tags:coffee" }, Without(ModuleId.Sleep));

        // The pair goes with its sleep half; heart values belong to no module and stay.
        Assert.Equal(["strain.overall", "hc.restingHeartRate"], shown.Select(h => h.Key));
    }

    [Fact]
    public void Reviews_show_crashes_of_the_period_without_rows_of_modules_outside_the_report()
    {
        var sleep = Feature("sleep.quality", ModuleId.Sleep);
        var strain = Feature("strain.overall", ModuleId.Strain);
        var symptom = Feature("symptoms.max", ModuleId.Symptoms);
        var reviews = new[] { Review(D(11, 10), sleep, strain, symptom), Review(D(11, 1), strain), Review(D(10, 31), strain) };

        var shown = ReportBuilder.Reviews(reviews, new HashSet<string> { "symptoms.max" }, Without(ModuleId.Sleep),
            D(11, 1), Today);

        Assert.Equal([D(11, 10), D(11, 1)], shown.Select(r => r.StartDay));
        Assert.Equal(["strain.overall"], shown[0].Rows.Select(r => r.Key));
    }
}
