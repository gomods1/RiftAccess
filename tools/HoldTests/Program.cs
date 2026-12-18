using RiftAccess.Audio;
using RiftAccess.Gameplay;

// Pure timing tests. The game, its assemblies and the input bot are not used here.
int assertions = 0;
void Require(bool ok, string detail)
{
    assertions++;
    if (!ok) throw new Exception(detail);
}
Require(HoldPattern.WyrmBeats(0) == 1, "Invalid source length floors to one");
Require(HoldPattern.WyrmBeats(2) == 1, "Head plus one segment");
Require(HoldPattern.WyrmBeats(4) == 3, "The head is not a held beat");
var regular = new HoldPattern(20f, 1f, 3);
Require(regular.Start == 16 && regular.Warning == 19 && regular.Release == 23, "Scratch, drum, press and lift");
Require(regular.OverlapsReadyChime(-.4f, .64f), "Chime during a count");
Require(regular.OverlapsReadyChime(.75f, 2.25f), "Chime would cover the beginning");
Require(regular.OverlapsReadyChime(-1.6f, -.1f), "Protect the closing drum");
Require(!regular.OverlapsReadyChime(.95f, 2.45f), "Chime clears the first stroke");
Require(!regular.OverlapsReadyChime(-1.9f, -.4f), "Chime after the drum");
Require(!default(HoldPattern).OverlapsReadyChime(-.2f, .2f), "No count, regular chime");
Require(!regular.CanStart(-.55f,.5f,false), "Do not give a short false duration after seek");
Require(regular.CanStart(-.55f,.5f,true), "Resume an interrupted scratch");
Require(!regular.CanStart(.25f,.9f,false), "Stay outside the FMOD queue");
Require(!regular.CanStart(-.55f,-.2f,true), "Don't replay past the drum");
Require(!new HoldPattern(20f,1f,0).CanStart(.1f,.2f,false), "No scratch for taps");
Require(regular.SameHead(20.001f,1f) && !regular.SameHead(20.12f,1f), "Compare actual note");
float arrival = HoldPattern.WyrmArrival(1f,316f,9);
var longNote = new HoldPattern(arrival,1f,29);
Require(arrival==325 && longNote.Start==320 && longNote.Warning==324 && longNote.Release==354,
    "29-beat note, four-beat preview, 29-beat key press");
var four = new HoldPattern(20,1,4);
var five = new HoldPattern(20,1,5);
Require(four.Start==15 && four.Release==24 && !four.Announce,"Exactly four is a silent count");
Require(five.Start==15 && five.Release==25 && five.Announce, "Five is spoken over four");
Require(five.PreviewBeats==four.PreviewBeats && five.Beats!=four.Beats,"Speech disambiguates");
Require(!longNote.OverlapsEarlierWarning(316f), "Capped preview does not nest over a distant note");
var nested = new HoldPattern(HoldPattern.WyrmArrival(1f,108f,9),1f,15,false);
Require(nested.Start==101 && nested.OverlapsEarlierWarning(109f), "Secondary texture inside a long scratch");
Require(!nested.OverlapsEarlierWarning(97f), "Unrelated heads");
Require(!nested.OverlapsEarlierWarning(117f), "Simultaneous chord");
int combinations=0;
foreach (int bpm in new[] {60,75,100,104,120,130,145,171,190,210,250})
foreach (float lead in new[] {.5f,.75f,1f,1.5f,2f,3f,4f})
foreach (int length in Enumerable.Range(1,47))
foreach (float offset in new[] {-.3f,-.06f,0f,.3f})
{
    float beat = 60f / bpm;
    float head = 207.25f;
    var plan = new HoldPattern(head,lead,length);
    float start = plan.Start * beat + offset;
    float warning = plan.Warning * beat + offset;
    float press = plan.Head * beat + offset;
    float end = plan.Release * beat + offset;
    var silent = new HoldPattern(head,lead,length,false);
    Require(plan.Announce == (length > 4), "Speak above four");
    Require(plan.Warning - plan.Start == Math.Min(4,length), "Count up to four");
    Require(!silent.Announce && silent.Warning - silent.Start == length, "No speech still conveys full duration");
    Require(silent.Warning == plan.Warning && silent.Release == plan.Release, "Same lane warning and release with speech off");
    Require(plan.Head - plan.Warning == lead, "Normal warning interval");
    Require(Math.Abs(end-press-length*beat)<.00004,"Length to reproduce");
    Require(Math.Abs(warning-start-Math.Min(length,4)*beat)<.00004,"Scratch length");
    Require(Math.Abs(press-warning-lead*beat)<.00004,"Calibration independent");
    Require(Math.Abs(beat * HoldPattern.Rate(beat) - .5f) < .00001, "One continuous pressure cycle per beat");
    Require(plan.CanStart(.12f, .12f+plan.PreviewBeats*beat,false), "Full scratch fits");
    Require(!plan.CanStart(-.12f,plan.PreviewBeats*beat-.12f,false), "Late seeks withhold a partial count");
    combinations++;
}
foreach (int rate in new[] {44100, 48000, 96000})
{
    var clock = new HoldClock();
    ulong t = (ulong)rate * 100;
    ulong a = clock.Resolve(t, 2.4f, rate, t - (ulong)rate);
    ulong press = clock.Resolve(t + (ulong)(rate * 2.412), 0f, rate, t);
    ulong release = clock.Resolve(t + (ulong)(rate * 4.19), -1.8f, rate, t);
    Require(a == t && press - a == Math.Round(rate * 2.4), "Remove buffer jitter at the press");
    Require(release - press == Math.Round(rate * 1.8), "Pop at tail");
    ulong seek = t + (ulong)(rate * 5);
    Require(clock.Resolve(seek, 0f, rate, t) == seek, "Re-anchor on timeline change");
    clock.Reset();
    Require(clock.Resolve(seek + 53, 0f, rate, t) == seek + 53, "Pause forgets clock phase");
    Require(clock.Resolve(seek + 340, 0f, rate, seek) == seek + 340, "No scheduling into the past");
}
Console.WriteLine($"Passed {assertions} checks, {combinations} duration, tempo, lead and offset combinations.");
