namespace MochiDock.Core;
public readonly record struct AdapterCounter(string Id,long Received,long Sent);
/// <summary>What one <see cref="NetworkHistory.Update"/> measured: the byte deltas, the seconds since the last update and whether the link-speed guard dropped it.</summary>
public readonly record struct NetworkSampleResult(long Received,long Sent,double Interval,bool Rejected)
{
 public double DownRate => Interval>0?Received/Interval:0;
 public double UpRate => Interval>0?Sent/Interval:0;
}
public sealed class NetworkHistory {
 readonly Dictionary<string,(long Rx,long Tx)> previous=new();
 readonly Queue<(double Time,double Down,double Up)> samples=new();
 double? last;
 public long Received {get;private set;} public long Sent {get;private set;}
 public double Down {get;private set;} public double Up {get;private set;}
 public double PeakDown => samples.Count==0?0:samples.Max(s=>s.Down);
 public double PeakUp => samples.Count==0?0:samples.Max(s=>s.Up);
 /// <summary>
 /// Feeds one reading. <paramref name="maxBytesPerSecond"/> (the link capacity with headroom, null when unknown) rejects an impossible sample:
 /// it changes neither the live rate, the peak nor the totals (the baseline still moves on).
 /// </summary>
 public NetworkSampleResult Update(double now,IEnumerable<AdapterCounter> counters,double? maxBytesPerSecond=null) {
  long rx=0,tx=0; var current=new Dictionary<string,(long Rx,long Tx)>();
  foreach(var c in counters) { current[c.Id]=(c.Received,c.Sent); if(previous.TryGetValue(c.Id,out var old)) {rx+=Math.Max(0,c.Received-old.Rx);tx+=Math.Max(0,c.Sent-old.Tx);} }
  previous.Clear();foreach(var c in current)previous[c.Key]=c.Value;
  var interval=last.HasValue?now-last.Value:0;last=now;
  if(interval>0&&NetworkRateGuard.Exceeds(rx/interval,tx/interval,maxBytesPerSecond)) {while(samples.Count>0&&samples.Peek().Time<=now-60)samples.Dequeue();return new(rx,tx,interval,true);}
  Received+=rx;Sent+=tx;
  Down=interval>0?rx/interval:0;Up=interval>0?tx/interval:0;
  samples.Enqueue((now,Down,Up));while(samples.Count>0&&samples.Peek().Time<=now-60)samples.Dequeue();
  return new(rx,tx,interval,false);
 }
 public void ResetBaseline(){ previous.Clear();last=null;samples.Clear();Down=Up=0; }
}
