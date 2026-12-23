using LazyAPI;

static void Check(bool success, string message)
{
    if (!success) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

static void Reject(Action change, string message)
{
    try { change(); }
    catch (InvalidOperationException) { Check(true, message); return; }
    throw new Exception(message);
}

var guarded = new DispatchSlot<string>();
var previous = Guid.NewGuid();
var next = Guid.NewGuid();
bool pending = false;
guarded.Publish(Guid.Empty,previous,"live",()=>{},()=>!pending);
Check(guarded.Idle(previous),"router initially idle");
pending=true;
Reject(()=>guarded.Publish(previous,next,"new",()=>{}),"transfer scheduled between prepare and publish");
Check(!guarded.Idle(previous),"pending route blocks export");
pending=false;
Check(guarded.Enter()=="live","admit current callback");
try { Reject(()=>guarded.Publish(previous,next,"new",()=>{}),"callback overlaps publication"); }
finally { guarded.Exit(); }
guarded.Publish(previous,next,"new",()=>{},()=>true);
guarded.Restore(previous,next,"live",()=>!pending);
pending=true;
Check(!guarded.Idle(previous),"restore reinstates pending check");
var slot = new DispatchSlot<string>();
var initial = Guid.NewGuid();
var candidate = Guid.NewGuid();
var other = Guid.NewGuid();
var installs = 0;
void Install() => installs++;
string Read() => slot.Invoke(s => s, "offline");

Check(Read() == "offline" && !slot.Idle(Guid.Empty), "empty slot");
Reject(() => slot.Publish(Guid.Empty, initial, "old", () => throw new InvalidOperationException()), "failed install");
Check(Read() == "offline", "failed install published nothing");
slot.Publish(Guid.Empty, initial, "old", Install);
Reject(() => slot.Publish(Guid.Empty, candidate, "new", Install), "duplicate registration");
Reject(() => slot.Publish(initial, initial, "new", Install), "reused token");
Reject(() => slot.Restore(other, candidate, "other"), "mismatched rollback");
Check(slot.Idle(initial) && Read() == "old" && installs == 1, "stable owner");
Reject(() => slot.Invoke<string>(_ => throw new InvalidOperationException(), "offline"), "handler exception");
Check(slot.Idle(initial), "failed callback releases its lease");
var revision = 1;
var prepared = revision;
revision++;
Reject(() => slot.Publish(initial, candidate, "new", Install, candidateCurrent: () => prepared == revision),
    "configuration changed after prepare");
Check(slot.Idle(initial) && Read() == "old" && installs == 1, "stale candidate preserves previous handlers");
prepared = revision;
slot.Publish(initial, candidate, "new", Install, candidateCurrent: () => prepared == revision);
Check(!slot.Release(initial) && Read() == "new" && installs == 1, "retired instance cannot uninstall new owner");

using var entered = new ManualResetEventSlim();
using var finish = new ManualResetEventSlim();
int calls = 0;
var running = Task.Run(() => slot.Invoke(s =>
{
    Interlocked.Increment(ref calls);
    entered.Set();
    if (!finish.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
    return s;
}, "offline"));
try
{
    Check(entered.Wait(TimeSpan.FromSeconds(5)) && !slot.Idle(candidate), "busy snapshot");
    Reject(() => slot.Publish(candidate, other, "other", Install), "replacement while busy");
    slot.Restore(initial, candidate, "old");
    Check(Read() == "old" && !slot.Idle(initial), "rollback changes future requests only");
    Reject(() => slot.Publish(initial, other, "other", Install), "wait for previous request after rollback");
}
finally { finish.Set(); }
Check(await running == "new" && calls == 1 && slot.Idle(initial), "in-flight callback finishes once");
Check(!slot.Release(candidate) && slot.Release(initial) && Read() == "offline", "cleanup by current owner only");
