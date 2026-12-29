using System;
using System.Collections.Generic;
using Owner = FixtureChecker.SolidEdgeSource.Owner;

namespace FixtureChecker
{
    internal static class NativeThreadReaderTests
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        public static void Run()
        {
            var map=new Dictionary<int,Owner>();
            var body=new Owner { Name="BodyFeature_1",Color="Green (dull)" };
            var thread=new Owner { Name="Thread_1",Color="",Thread="7/16-20 UNF",
                Standard="ANSI Inch",Left=false };
            SolidEdgeSource.RecordOwner(map,195,body,false);
            SolidEdgeSource.RecordOwner(map,200,body,false);
            SolidEdgeSource.RecordOwner(map,195,thread,true);
            var wall=new Surface {Id=195,Color="Thread"};
            map[195].Apply(wall);
            Require(wall.Feature==body.Name && wall.Color==body.Color && wall.Thread==thread.Thread &&
                !wall.NativeHole && !wall.ThreadConflict && wall.ThreadLeft==false &&
                wall.ThreadStandard==thread.Standard && map[200].Thread==null,
                "Thread ownership must be per face and preserve original paint and geometry.");
            var copy=wall.ForOccurrence("Elbow:2");
            Require(copy.Id==195 && copy.ThreadLeft==false && copy.Thread==wall.Thread &&
                copy.ThreadStandard==thread.Standard,"A repeated fitting lost its thread evidence.");
            wall.Color="Red plastic";
            map[195].Apply(wall);
            Require(wall.Color=="Red plastic","Feature paint hid the actual cylinder finish.");

            var seed=thread;
            seed.Left=null;
            seed.MergeThread(thread,true);
            Require(!seed.ThreadConflict && seed.Left==false,"A compatible pattern lost its hand.");
            seed.MergeThread(new Owner(),true);
            Require(seed.ThreadConflict && seed.Thread==null,"A mixed pattern donated one tap to every copy.");
            var other=thread;
            other.Left=true;
            SolidEdgeSource.RecordOwner(map,195,other,true);
            SolidEdgeSource.RecordOwner(map,195,thread,true);
            map[195].Apply(wall);
            Require(wall.ThreadConflict && wall.ThreadLeft==null && wall.Thread==null,
                "One feature overwrote conflicting hand evidence.");
            other=thread;
            other.Thread="7/16-14 UNC";
            other.MergeThread(thread,true);
            Require(other.ThreadConflict,"Inconsistent pattern pitch was accepted.");
            Console.WriteLine("PASS native thread owners, face paint, repeated fittings, conflicting hand and pitch.");
        }
    }
}
