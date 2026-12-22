using System.Collections.Immutable;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public class CityHeatTests
{
    static RailwayProfile Rail=>RailwayProfiles.Bundled;
    static IEnumerable<JsonElement> Cases(JsonDocument d,string group)=>d.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();
    static JsonDocument Fixtures()=>JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/city-fixtures.json")));
    static MixedSessionState Empty()
    {
        var request=new EmptyWorldRequest(WorldCreationProfile.Id,"Heat",new(16,16,16),2);
        var terrain=TerrainWorld.Empty(request,TerrainProfiles.Bundled);
        return new(new(MixedWorld.FromTerrain(Rail,terrain)),TerrainProvenance.From(request));
    }
    static MixedSessionState Read(byte[] bytes)=>SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static MixedSessionState Replace(MixedSessionState s,CityState state,ClockState? clock=null)=>new(new(new MixedWorld(s.World.Profile,s.World.Terrain,
        s.World.Spatial.Capture(),s.World.Voxels,s.World.Slopes,s.World.Revision,city:new(s.World.Profile.City!,state))),s.Provenance,
        clock:clock??s.Clock.Capture(),random:s.Random.Capture(),revision:s.Revision);
    [Fact]
    public void Every_independent_heat_trace_matches_exact_Single_buffers_and_public_power_truncation()
    {
        using var fixtures=Fixtures();var count=0;
        foreach(var row in Cases(fixtures,"heat"))
        {
            var input=row.GetProperty("input");var expected=row.GetProperty("expected");
            var size=input.GetProperty("size");var heat=CityHeatState.Empty(new(size[0].GetInt32(),size[1].GetInt32(),16));
            foreach(var rho in input.GetProperty("rho").EnumerateArray()) heat=heat with {Rho=heat.Rho.SetItem(heat.Index(rho[0].GetInt32(),rho[1].GetInt32()),rho[2].GetSingle())};
            var n=0;
            foreach(var action in input.GetProperty("actions").EnumerateArray())
            {
                if(action.GetProperty("kind").GetString()=="deposit")
                {
                    var p=action.GetProperty("hv");heat=CityHeat.Deposit(heat,new(UpdateFrequencyHours:action.GetProperty("frequency").GetInt32()),p[0].GetInt32(),p[1].GetInt32(),action.GetProperty("delta").GetSingle());
                }
                else heat=CityHeat.Diffuse(heat,new());
                var trace=expected.GetProperty("trace")[n++];var i=0;
                foreach(var p in input.GetProperty("probes").EnumerateArray())
                {
                    var at=heat.Index(p[0].GetInt32(),p[1].GetInt32());
                    Assert.Equal(trace.GetProperty("q")[i].GetSingle(),heat.Q[at]);
                    Assert.Equal(trace.GetProperty("back")[i++].GetSingle(),heat.Back[at]);
                }
            }
            var j=0;foreach(var p in input.GetProperty("publicReads").EnumerateArray())
                Assert.Equal(expected.GetProperty("publicValue")[j++].GetInt32(),CityHeat.Value(heat,new(),p[0].GetInt32(),p[1].GetInt32()));
            count++;
        }
        Assert.Equal(11,count);
    }
    [Fact]
    public void All_independent_HV_vectors_preserve_distinct_read_and_deposit_indexes_and_source_bounds()
    {
        using var fixtures=Fixtures();var count=0;
        foreach(var row in Cases(fixtures,"coordinates"))
        {
            var input=row.GetProperty("input");var xy=input.GetProperty("xy");var expected=row.GetProperty("expected").GetProperty("hv");
            var space=new WorldSpace(16,input.GetProperty("worldV").GetInt32(),16);var p=new Location(xy[0].GetInt32(),xy[1].GetInt32(),2);var hv=space.ToStorage(p);
            Assert.Equal(expected[0].GetInt32(),hv.H);Assert.Equal(expected[1].GetInt32(),hv.V);
            var heat=CityHeatState.Empty(space);
            if(hv.H<0||hv.V<0)Assert.Throws<ArgumentOutOfRangeException>(()=>CityHeat.Deposit(heat,new(),hv.H,hv.V,4));
            else
            {
                heat=CityHeat.Deposit(heat,new(),hv.H,hv.V,4);
                Assert.Equal(10,heat.Q[heat.Index(hv.H,hv.V)]);Assert.Equal(0,CityHeat.Value(heat,new(),hv.H,hv.V));
            }
            count++;
        }
        Assert.Equal(8,count);
    }
    [Fact]
    public void New_fields_timer_captured_interval_buffer_borders_and_worlds_continue_exactly_after_reopen()
    {
        var before=CityHeat.Enable(Empty());var initial=SaveCodec.Write(before);var state=before.World.City!.State;
        Assert.Equal(600,state.HeatCallback!.Interval);Assert.Equal(before.Clock.Time.AbsoluteMinute+600,state.HeatCallback.DueMinute);
        Assert.All(state.Heat.Q,v=>Assert.Equal(0,v));Assert.All(state.Heat.Back,v=>Assert.Equal(0,v));
        Assert.Equal(0,state.Heat.Rho[state.Heat.Index(0,0)]);Assert.Equal(0.8f,state.Heat.Rho[state.Heat.Index(16,16)]);
        var heat=CityHeat.Deposit(state.Heat,state.Settings,2,2,4);
        heat=heat with {Q=heat.Q.SetItem(heat.Index(0,0),3),Back=heat.Back.SetItem(heat.Index(0,0),7)};
        before=Replace(before,state with {Heat=heat,Settings=state.Settings with {UpdateFrequencyHours=3}});
        var reopened=Read(SaveCodec.Write(before));var isolated=CityHeat.Enable(Empty());
        for(var i=0;i<1200;i++)
        {
            before.AdvanceOneMinute();reopened.AdvanceOneMinute();
            if(i is 598 or 599 or 600 or 1199)Assert.Equal(SaveCodec.Write(before),SaveCodec.Write(reopened));
        }
        var after=before.World.City!.State;
        Assert.Equal(600,after.HeatCallback!.Interval);Assert.Equal(state.HeatCallback.Registration,after.HeatCallback.Registration);
        Assert.Equal(3,after.Heat.Q[heat.Index(0,0)]);Assert.Equal(7,after.Heat.Back[heat.Index(0,0)]);
        Assert.Equal(initial,SaveCodec.Write(isolated));Assert.Equal(JsonSerializer.Serialize(before.Random.Capture()),JsonSerializer.Serialize(reopened.Random.Capture()));
    }
    [Fact]
    public void Validated_heat_buffers_still_require_matching_dimensions_and_buffer_roles()
    {
        var space = new WorldSpace(3,3,8);
        var heat = CityHeatState.Empty(space);
        heat.Validate(space);
        (heat with {}).Validate(space);
        Assert.Throws<ArgumentException>(() => (heat with { HorizontalSize = 4 }).Validate(space));
        Assert.Throws<ArgumentException>(() => heat.Validate(new WorldSpace(4,3,8)));
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.Throws<ArgumentException>(() => (heat with { Q = heat.Q.SetItem(0,invalid) }).Validate(space));
            Assert.Throws<ArgumentException>(() => (heat with { Back = heat.Back.SetItem(0,invalid) }).Validate(space));
            Assert.Throws<ArgumentException>(() => (heat with { Rho = heat.Rho.SetItem(0,invalid) }).Validate(space));
        }
        var negative = heat.Q.SetItem(0,-1);
        (heat with { Q = negative, Back = negative }).Validate(space);
        Assert.Throws<ArgumentException>(() => (heat with { Rho = negative }).Validate(space));
    }

    [Fact]
    public void Deposit_clamp_power_and_diffusion_failures_are_checked_without_mutating_prior_buffers()
    {
        var heat=CityHeatState.Empty(new(3,3,8));var settings=new CityDevelopmentSettings();
        var negative=CityHeat.Deposit(heat,settings,2,2,-4);Assert.Equal(-10,negative.Q[negative.Index(2,2)]);
        Assert.Throws<ArgumentException>(()=>CityHeat.Value(negative,settings,1,1));
        Assert.Equal(0,CityHeat.Diffuse(negative,settings).Q[negative.Index(2,2)]);
        Assert.Throws<ArgumentException>(()=>CityHeat.Deposit(heat,settings,0,0,float.MaxValue));
        Assert.Throws<ArgumentException>(()=>CityHeat.Deposit(heat,settings,0,0,float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(()=>CityHeat.Deposit(heat,settings,-1,0,1));
        var huge=heat with {Q=heat.Q.SetItem(heat.Index(2,2),float.MaxValue)};
        Assert.Throws<OverflowException>(()=>CityHeat.Value(huge,settings with {LandValuePower=1},1,1));
        Assert.Throws<ArgumentException>(()=>CityHeat.Diffuse(huge,settings with {Alpha=float.MaxValue}));
        Assert.All(heat.Q,v=>Assert.Equal(0,v));
        Assert.Equal(10,CityHeat.Value(heat with {Q=heat.Q.SetItem(heat.Index(1,1),8)},settings,0,0));
    }
    [Fact]
    public void Failed_diffusion_and_later_same_minute_consumer_restore_complete_save_and_random_queue()
    {
        var s=CityHeat.Enable(Empty());var city=s.World.City!.State;var minute=s.Clock.Time.AbsoluteMinute;
        var heat=city.Heat with {Q=city.Heat.Q.SetItem(city.Heat.Index(2,2),float.MaxValue)};
        var timer=city.HeatCallback! with {DueMinute=minute+1};
        s=Replace(s,city with {Heat=heat,Settings=city.Settings with {Alpha=float.MaxValue},HeatCallback=timer},new(minute,1,[timer]));
        var bytes=SaveCodec.Write(s);Assert.Throws<ArgumentException>(()=>s.AdvanceOneMinute());Assert.Equal(bytes,SaveCodec.Write(s));
        // P7-26 binds the production development consumer; a controlled
        // unavailable one keeps the later same-minute failure explicit.
        var later=new ScheduledAction(1,1,minute+1,CityHandlers.Development,60);
        s=Replace(s,city with {HeatCallback=timer,DevelopmentCallback=later},new(minute,2,[timer,later]));
        s=new(s.Construction,s.Provenance,clock:s.Clock.Capture(),random:s.Random.Capture(),revision:s.Revision,
            cityCallback:(_,_,_,handler)=>handler==CityHandlers.Development ? throw new CityConsumerUnavailableException("development") : null!);
        bytes=SaveCodec.Write(s);Assert.Throws<CityConsumerUnavailableException>(()=>s.AdvanceOneMinute());Assert.Equal(bytes,SaveCodec.Write(s));
    }
    [Fact]
    public void Actual_terrain_notifications_rescan_only_changed_voxels_and_preview_is_inert()
    {
        var s=CityHeat.Enable(Empty());var before=SaveCodec.Write(s);var p=new Location(10,10,2);
        var draft=MixedTerrain.Draft(s.World);var plan=draft.Preview(p,"raise");Assert.True(plan.Legal);Assert.Equal(before,SaveCodec.Write(s));
        draft.Apply(plan);var candidate=MixedTerrain.Replace(s.Construction,draft.Finish(),s.Clock.Time);
        var after=s.Successor(s.Revision,candidate,false);Assert.Equal(before,SaveCodec.Write(s));
        Assert.All(plan.Changes,c=>{
            var hv=after.World.Terrain.Space.ToStorage(c.Position);
            Assert.Equal(0.4f,after.World.City!.State.Heat.Rho[cityIndex(hv)]);
        });
        int cityIndex(StoragePosition hv)=>after.World.City!.State.Heat.Index(hv.H,hv.V);
        Assert.Equal(0.8f,after.World.City!.State.Heat.Rho[after.World.City.State.Heat.Index(15,15)]);
        Assert.Equal(SaveCodec.Write(after),SaveCodec.Write(Read(SaveCodec.Write(after))));
    }
    static MixedWorld Column(MixedWorld basis, IEnumerable<(int Z, RoadComponent? Road)> slots)
    {
        var traffic=slots.Select((s,i)=>new RailwayVoxel(new Location(10,10,s.Z),i+10,RailwayVoxelKind.Traffic,
            new TrafficComponents(Rail:new(Rail.Bindings.First(b=>b.Handler==RailwayHandler.Normal&&b.Variant==0).Reference,0),Road:s.Road))).ToImmutableArray();
        var entities=basis.Terrain.Spatial.Entities.AddRange(traffic.Select(v=>new SpatialEntity(v.OwnerId,0,basis.Profile.TrafficOwner,v.Position,
            Footprint.Box(new(new(0,0,0),1,1,1),true),true,false,0)));
        return new(basis.Profile,basis.Terrain,new(30,entities),traffic,[],basis.Revision,city:basis.City);
    }
    [Fact]
    public void Every_independent_conductivity_vector_scans_real_terrain_and_Traffic_in_source_order()
    {
        using var fixtures=Fixtures();var count=0;
        foreach(var row in Cases(fixtures,"conductivity"))
        {
            var input=row.GetProperty("input");var slots=input.GetProperty("column").EnumerateArray().ToArray();var s=CityHeat.Enable(Empty());
            var t=s.World.Terrain;
            if(slots.Any(x=>x.GetProperty("kind").GetString()=="mountain"))
            {
                var draft=MixedTerrain.Draft(s.World);draft.Apply(draft.Preview(new(10,10,2),"raise"));t=draft.Finish();
            }
            t=new(t.Profile,t.Name,new(16,16,16),input.GetProperty("water").GetInt32()+2,t.Cells,t.Spatial.Capture(),t.Occupants,t.Revision);
            var roads=Rail.City!.Roads.ToArray();var roadSlots=new List<(int,RoadComponent?)>();var n=0;
            foreach(var slot in slots.Where(x=>x.GetProperty("kind").GetString()=="traffic"))
            {
                RoadComponent? component=null;
                if(slot.TryGetProperty("road",out var road)&&road.ValueKind!=JsonValueKind.Null)
                {
                    roads[n]=roads[n] with {Style=road.GetProperty("major").GetInt32()>=2 ? "street":"footpath",
                        Sidewalk=road.GetProperty("pavement").GetBoolean()?"pavement":"shoulder"};
                    component=new(roads[n++].Reference,1);
                }
                roadSlots.Add((4+roadSlots.Count,component));
            }
            var city=new CityProfile(Rail.City.Packs,Rail.City.Bindings,Rail.City.Structures,roads,Rail.City.Ground);
            var rail=new RailwayProfile(t.Profile,Rail.Bindings,Rail.FleetProfile,Rail.Stations,city);
            var basis=new MixedWorld(rail,t,t.Spatial.Capture(),[],[],t.Revision,city:CityGraph.Empty(city,t.Space));
            Assert.Equal(row.GetProperty("expected").GetProperty("rho").GetSingle(),CityHeat.Conductivity(Column(basis,roadSlots),new(10,10,2)));count++;
        }
        Assert.Equal(9,count);
    }
    [Fact]
    public void Traffic_road_attach_notifies_but_detach_with_rail_and_outlook_changes_retain_stale_conductivity()
    {
        var empty=CityHeat.Enable(Empty()).World;var road=new RoadComponent(Rail.City!.Roads[0].Reference,1);
        var before=Column(empty,[(4,road)]);var hv=before.Terrain.Space.ToStorage(new(10,10,4));var i=before.City!.State.Heat.Index(hv.H,hv.V);
        // A retained Traffic's null road setter only invalidates its outlook.
        var voxel=before.Voxels.Single();var entity=before.Spatial.Entities.Single(e=>e.Id==voxel.OwnerId);
        var state=before.City.State with {Heat=before.City.State.Heat with {Rho=before.City.State.Heat.Rho.SetItem(i,0.123f)}};
        before=new(before.Profile,before.Terrain,before.Spatial.Capture(),before.Voxels,[],city:new(before.City.Profile,state));
        var removed=before.Replace(before.Revision,before.Terrain,before.Spatial.Capture() with {Entities=before.Spatial.Entities.Replace(entity,entity with {Revision=1})},
            [voxel with {Traffic=voxel.Traffic! with {Road=null}}],[]);
        Assert.Equal(0.123f,removed.City!.State.Heat.Rho[i]);
        var attached=removed.Replace(removed.Revision,removed.Terrain,removed.Spatial.Capture() with {Entities=removed.Spatial.Entities.Select(e=>e with {Revision=2}).ToImmutableArray()},[voxel],[]);
        Assert.Equal(CityHeat.Conductivity(attached,voxel.Position),attached.City!.State.Heat.Rho[i]);
        var gone=attached.Replace(attached.Revision,attached.Terrain,new(30,[]),[],[]);
        Assert.Equal(0.8f,gone.City!.State.Heat.Rho[i]);
    }
    [Fact]
    public void Train_movement_and_station_counter_updates_retain_heat_identity()
    {
        var session=BackendPerformanceFixture.Open("small");
        var trainId=session.Fleet!.Trains[0].Id;
        // Trains start on a platform in this fixture; advance past the initial stop so the tick moves cars across voxels.
        while (FleetMovement.Tick(session,trainId).Candidate.World.Voxels.SequenceEqual(session.World.Voxels))
            session.AdvanceOneMinute();
        var world=session.World;
        var heat=world.City!.State.Heat;
        var moved=FleetMovement.Tick(session,trainId).Candidate.World;
        Assert.NotSame(world,moved);
        Assert.False(world.Voxels.SequenceEqual(moved.Voxels));
        Assert.Same(heat,moved.City!.State.Heat);
        var graph=world.Stations!;var station=graph.Buildings[0];
        var updated=station with {Revision=station.Revision+1,Trains=station.Trains with {Today=station.Trains.Today+1}};
        var stations=new StationGraph(graph.Profile,graph.Buildings.Replace(station,updated),graph.Platforms,
            graph.Passages,graph.NextStationName,graph.NextPlatformName,graph.Listeners,graph.ListenerMemberships);
        var spatial=world.Spatial.Capture() with {Entities=world.Spatial.Entities.Select(e=>e.Id==station.Id?e with {Revision=updated.Revision}:e).ToImmutableArray()};
        var counted=world.Replace(world.Revision,world.Terrain,spatial,world.Voxels,world.Slopes,stations:stations);
        Assert.Same(heat,counted.City!.State.Heat);
    }

    [Fact]
    public void Checked_notifications_match_full_occupancy_comparison_for_owner_and_road_changes()
    {
        var empty=CityHeat.Enable(Empty()).World;
        var road=new RoadComponent(Rail.City!.Roads[0].Reference,1);
        var basis=Column(empty,[(4,road),(5,null)]);
        // Distinct stale values make missed notifications and extra notifications visible.
        var heat=basis.City!.State.Heat;
        heat=heat with {Rho=heat.Rho.Select((_,i)=>0.1f+i*0.0001f).ToImmutableArray()};
        basis=new(basis.Profile,basis.Terrain,basis.Spatial.Capture(),basis.Voxels,[],
            city:new(basis.City.Profile,basis.City.State with {Heat=heat}));
        var first=basis.Voxels[0];var top=basis.Voxels[1];
        RailwayVoxel[][] changes=[
            [first,top], // unchanged owners and payloads
            [first with {Traffic=first.Traffic! with {Road=null}},top], // deliberate detach gap
            [first with {Traffic=first.Traffic! with {Road=road with {Edges=4}}},top], // outlook gap
            [first,top with {Traffic=top.Traffic! with {Road=road}}],
            [first with {Traffic=first.Traffic! with {Road=road with {Definition=Rail.City.Roads[1].Reference}}},top],
            [first], // removing the upper rail unmasks the road
            [],
            [first,top with {Position=new(11,10,5)}], // same owner moves columns
            [first,top with {OwnerId=30}], // same occupied cell, different owner
            [first,top,top with {OwnerId=30,Position=new(11,10,5)}]
        ];
        foreach(var voxels in changes)
        {
            var entities=voxels.Select(v=>new SpatialEntity(v.OwnerId,v.OwnerId<30?1:0,
                basis.Profile.TrafficOwner,v.Position,Footprint.Box(new(new(0,0,0),1,1,1),true),true,false,0)).ToImmutableArray();
            var after=basis.Replace(basis.Revision,basis.Terrain,new(31,entities),voxels,[]);
            AssertFullNotifications(basis,after);
            if(ReferenceEquals(voxels,changes[0]) || ReferenceEquals(voxels,changes[1]) || ReferenceEquals(voxels,changes[2]))
                Assert.Same(heat,after.City!.State.Heat);
        }
    }

    // Independent oracle for the original complete footprint scan. Compare every
    // buffer entry so compatibility gaps and retained borders are also covered.
    static void AssertFullNotifications(MixedWorld before, MixedWorld after)
    {
        var old=before.Spatial.Entities.SelectMany(e=>e.Footprint.At(e.Anchor).Select(c=>(c.Position,e.Id))).ToDictionary(c=>c.Position,c=>c.Id);
        var current=after.Spatial.Entities.SelectMany(e=>e.Footprint.At(e.Anchor).Select(c=>(c.Position,e.Id))).ToDictionary(c=>c.Position,c=>c.Id);
        var columns=old.Keys.Concat(current.Keys).Where(p=>old.GetValueOrDefault(p)!=current.GetValueOrDefault(p))
            .Select(p=>p with {Z=0}).ToHashSet();
        foreach(var voxel in after.Voxels)
            if(voxel.Traffic?.Road is {} road && before.At(voxel.Position)?.Traffic?.Road?.Definition!=road.Definition)
                columns.Add(voxel.Position with {Z=0});
        var heat=before.City!.State.Heat;var rho=heat.Rho.ToBuilder();
        foreach(var p in columns)
        {
            var hv=after.Terrain.Space.ToStorage(p);
            rho[heat.Index(hv.H,hv.V)]=CityHeat.Conductivity(after,p);
        }
        Assert.Equal<float>(rho.ToImmutable(),after.City!.State.Heat.Rho);
        Assert.Equal<float>(heat.Q,after.City.State.Heat.Q);
        Assert.Equal<float>(heat.Back,after.City.State.Heat.Back);
    }

    [Fact]
    public void Multi_cell_slope_assignment_and_removal_match_full_notifications()
    {
        var before=CityHeat.Enable(Empty());var world=before.World;
        var plan=SlopeRailwayConstruction.PreviewBuild(world,new(10,10,2),Heading.East);
        Assert.True(plan.Legal,plan.Reason);
        var built=SlopeRailwayConstruction.Apply(before.Construction,plan,before.Clock.Time);
        Assert.Contains(built.World.Spatial.Entities,e=>e.Footprint.Members.Length==8);
        AssertFullNotifications(world,built.World);
        var removal=SlopeRailwayConstruction.PreviewRemoval(built.World,new(10,10,2),Heading.East);
        Assert.True(removal.Legal,removal.Reason);
        var removed=SlopeRailwayConstruction.Apply(built,removal,before.Clock.Time);
        AssertFullNotifications(built.World,removed.World);
    }

    [Fact]
    public void Service_reachable_fixture_emits_exact_diffusion_continuation_without_a_controlled_dispatcher()
    {
        var s=CityHeat.Enable(Empty());var world=CityHeat.Deposit(s.World,s.World.Terrain.Space.ToLocation(new(2,2,2)),4);
        s=s.Successor(s.Revision,new(world,s.Construction.Accounts),false);
        for(var i=0;i<599;i++)s.AdvanceOneMinute();
        var bytes=SaveCodec.Write(s);var path=Environment.GetEnvironmentVariable("FREETRAIN_CITY_HEAT_OUTPUT");
        if(path!=null)File.WriteAllBytes(path,bytes);
        var reopened=Read(bytes);s.AdvanceOneMinute();reopened.AdvanceOneMinute();Assert.Equal(SaveCodec.Write(s),SaveCodec.Write(reopened));
        var heat=s.World.City!.State.Heat;
        Assert.Equal(3.7559995651245117f,heat.Q[heat.Index(2,2)]);
        Assert.Equal(1.5360000133514404f,heat.Q[heat.Index(2,1)]);
        if(path!=null)File.WriteAllText(path+".snapshot.json",JsonSerializer.Serialize<FreeTrain.Online.Contracts.WireMessage>(MixedWire.Snapshot(s,1),FreeTrain.Online.Contracts.WireJson.CreateOptions()));
    }

    [Fact]
    public void Construction_uses_actual_center_value_times_area_and_default_live_and_detached_consumers()
    {
        var s=CityHeat.Enable(Empty());var d=Rail.City!.Structures.First(d=>d.Kind==CityStructureKind.Fixed&&d.SizeX>1&&d.SizeY>1);
        var structure=new CityStructure(1,0,d.Reference,new(8,8,2),d.MinimumHeight,false,null,[],[]);
        var center=new Location(8+d.SizeX/2,8+d.SizeY/2,2);var hv=s.World.Terrain.Space.ToStorage(center);
        var city=s.World.City!.State;
        s=Replace(s,city with {Heat=city.Heat with {Q=city.Heat.Q.SetItem(city.Heat.Index(hv.H+1,hv.V+1),1024)}});
        Assert.Equal(80L*d.SizeX*d.SizeY,CityHeat.TotalLandValue(s.World,structure));
        // No callback adapter is loaded from this save. Completion samples the
        // actual zero field and passes that result to the existing valuation.
        var restored=Read(SaveCodec.Write(CityPersistenceTests.Fixture(false)));
        // Both runtimes start from the same activated hourly development timer and
        // open stock market; only the live minute would activate them (CITY-D024,
        // ECON-D037).
        var c=restored.Clock.Capture();var (activated,timer)=CityDevelopmentSearch.Activate(restored.World,c.AbsoluteMinute,c.NextOrder);
        c=c with {NextOrder=c.NextOrder+1,Pending=c.Pending.Add(timer).OrderBy(a=>a.DueMinute).ThenBy(a=>a.Order).ToImmutableArray()};
        var (opened,oc,or)=StockQueue.OpenStocks(new(activated,restored.Construction.Accounts),c,restored.Random.Capture());
        restored=new(opened,restored.Provenance,clock:oc,random:or,revision:restored.Revision+2);
        var detached=CityConstruction.AdvanceOneMinute(new(restored.Construction,restored.Clock.Capture(),restored.Random.Capture()));
        restored.AdvanceOneMinute();
        var complete=restored.World.City!.State.Structures.Single(b=>b.Id>20);
        Assert.Equal(0,complete.Subsidiary!.TotalLandValue);
        Assert.Equal(timer,detached.Construction.World.City!.State.DevelopmentCallback);
        Assert.Equal(JsonSerializer.Serialize(restored.World.City.State),JsonSerializer.Serialize(detached.Construction.World.City!.State));
    }

}
