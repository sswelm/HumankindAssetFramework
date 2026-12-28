"""Fixtures for the vehicle_rig drill (tools/vehiclerig_drill.sh): the branches of the script no saved recipe takes, each a
small glTF under <out>/models and a Lab recipe under <out>/recipes - the drill's jobs writer (VehicleRigJobs.cs) turns the
recipes into jobs exactly as it turns the saved ones, so a fixture runs the script on the Lab's own argument shape.

    python vehiclerig_fixtures.py <out dir>          -> writes the models and recipes; prints one line per recipe: FIXTURE <key>
    python vehiclerig_fixtures.py --exits <jobs>     -> the jobs of <out>/recipes_exit post-edited into what the Lab's builder never
                                                        writes (a malformed tagged token, a dial Python cannot parse), their keys
                                                        EXIT:1:<key> / DIES:1:<key> for stops, unchanged for valid argument variants

Stage 1 (step (b)):
  fx_b_ignore        two boxes under a turned root; one Ignored (deleted), one Body
  fx_b_placement     a part placed (offset and scale: the PLACED line) and a placement naming a part the file has not (the WARN)
  fx_b_orient        the model orientation (30, 10, -20): the straighten line before rigging
  fx_b_shared        two nodes instancing ONE mesh, one mirrored (scale -1): a shared datablock copied at apply, its faces flipped
  fx_b_merge         a second model (turned 30 degrees, scaled 2 x 1 x 1, an empty helper, an animated node and an icosphere
                     placeholder by signature) merged in: the MERGE lines, the B_ names, the purge, B's action in the scene
  fx_b_skinned       a skinned two-bone rig with a clip: the bone-shape purge at import, the vertex groups cleared and the
                     armature dropped at the flatten, the action kept
  fx_b_single        ONE mesh object of three loose boxes: the split into loose parts (the walk's vertex, edge and face order)
  fx_b_bright        a brightness factor on flat, directly textured and tinted materials (the line's counts)
  fx_b_merge2        static tracks (the STATIC line AFTER the merge lines) beside a second model of two nodes instancing ONE mesh,
                     one mirrored (the merge's own datablock copy and flip_normals), brightened on its own (the second-model line)
  fx_b_orient also names an Ignore part the file has not (0 deleted); fx_b_placement also places a part with a zero scale (the WARN, scale 1)
Stage 2 (step (c), the weld tiers):
  fx_c_weld          a box of 24 per-face vertices (a glTF's seams) over two materials, BODY at 50: the weld within each material
                     to 16 (the material border stays split), every box edge sharp (90 degrees), then the decimate at ratio 0.5 on
                     it; the 8-vertex box beside it sits at its target and keeps its datablock
  fx_c_soup_flat     a flat 6 x 6 grid of triangles in the RIGGING tier at 90: the limited dissolve joins every coplanar face into
                     one n-gon and collapses the straight-run vertices, the triangulate cuts the square, the decimate follows
  fx_c_soup_railing  the fx_c_soup_L strip and a flat 6 x 6 grid in the RAILING tier at 60 (role 24, names in the railingreduce= tag)
  fx_c_soup_chain    the same strip and grid in the CHAIN tier at 70 (role 26, names in the chainreduce= tag, which only a marked part sends)
  fx_c_deck          the fx_c_grid seam grid in the DECK tier at 60 beside a BODY box at 50 (role 27, names in the deckreduce= tag, which
                     only a marked part sends): a WELD tier, so the seam welds before the collapse, right after BODY
  fx_c_secondaries   the same seam grid in the SECONDARIES tier at 60 beside a GUN box at 50 (role 28, names in the
                     secondariesreduce= tag, which only a marked part sends): a WELD tier, right after GUN, on the body bone
  fx_c_caterpillar_static  the same seam grid marked Caterpillar under tracksStatic, the Caterpillar dial at 60 (caterpillarreduce=<percent>,
                     sent above 0; the names at argv[10]) beside a TURRET box at 50: static tracks are a WELD tier, right after WHEEL
  fx_c_soup_L        a flat L-shaped strip in the SHROUD tier at 50: the dissolve leaves a CONCAVE n-gon, so the ear clipping's
                     kd-tree of concave corners decides the ears; a lone flat quad beside it takes the quad rule
  fx_c_soup_attributes custom normals, vertex colours and two UV layers through the soup operators
  fx_c_soup_wound    faces wound against each other in the RIGGING tier at 90 (2026-11-25): dissolve_limit runs with delimit
                     {'NORMAL'} - the unset flag slot's default - so an edge between two such faces is never joined and a vertex
                     on one is judged by its plain edge angle. Patch: a flat 7 x 7 grid with a third of its cells' second
                     triangles turned over; Seam: a flat 7 x 7 grid whose upper half is turned over, the row between the halves
                     a zigzag of 4 degrees (under the limit by its plain angle, over it by the angle scaled with the faces')
  fx_d_chunk_splice  an earlier BSP cell deletes an edge queued for a later cell: the script dies in stage 2
  fx_c_soup_bumpy    a 60 x 40 bumpy grid (4,800 faces) in the RIGGING tier at 80: over the 4,000-face cap, the dissolve runs
                     per BSP cell on the cell's interior edges and vertices
  fx_c_scaled        the seamed grid on a node scaled (2, 1, 0.5) and turned: the weld distance from o.dimensions after
                     transform_apply (the extents of the baked mesh at an identity matrix), BODY at 60
  fx_c_grid          a bumpy 9 x 9 grid with its middle row of vertices doubled (one seam), BODY at 60: the weld, then the decimate
                     collapse to the dial, the new mesh datablock named after the old
  fx_c_tiers         four tiers in one scene: BODY at 50 and STRUCTURE at 30 on two grids, a STRUCTURE name the scene has not (the
                     WARN), a DETAIL dial of exactly 0.5 (the tier skipped), a RUDDER dial of 120 (clamped: "dial 95%")
  fx_r_turret_reduce the TURRET tier (2026-10-16): a seamed 11x11 grid marked Turret at 60 % beside a hull - weld, then collapse
  fx_r_turret_tiers  Wheel -> Turret -> Gun order, turret dial clamped at 95, material borders kept split during the weld
  fx_r_turret_threshold exactly 0.5 skips the turret tier entirely, including the weld
Stage 2, the ADD pass (2026-12-02: a weld tier at a NEGATIVE dial adds vertices and rounds the part; vehicle_rig.py _add_vertices):
  fx_a_dome          a dome of 3 rings of 8 flat panels with a UV seam column, a fan of per-panel apex vertices and a flat brim on a
                     second material, marked Turret at -100: the weld across the seam, the apex and the material border; smooth
                     panels rounded by their fans' normals, the brim's hard foot (75 degrees) and open rim by their outlines; two
                     passes; the Turret bone measured from the rounded mesh
  fx_a_tiers         six tiers in one scene: BODY at +50 (a reduction beside the additions), TURRET at -40, GUN at -100 on an
                     eight-sided open tube (the gunreduce= tag; its smallest step is 24 of its 16 vertices, past the dial's end:
                     "none added ... more than the dial's -100% gives"), DETAIL at -100 on a six-sided one (its two rims fit: 12 -> 24), STRUCTURE at
                     -100 on a two-material box (welded 24 -> 8 across the border, nothing to round, every edge hard), and DEFAULT at
                     -60 (the defaultreduce= tag and its names file at a negative dial)
  fx_a_budget        the eight-sided tube as BODY at -50: 8 vertices to spend where the smallest step is 24 - nothing added, the
                     hard edges still marked, and the line says so ("16 -> 16 verts ... none added: the smallest step is 24
                     vertices, more than the dial's -100% gives"); and the dome as DETAIL at -10: 3 vertices to spend, and the
                     line names the dial its smallest step needs ("... a dial of -N%")
  fx_a_rope          the four rope tiers at -50 (never an ADD pass: no line), a DETAIL dial of exactly -0.5 (skipped), a RUDDER
                     dial of -400 (clamped: "dial -100%")
  fx_a_book          three bent pages on one spine (an edge of three faces, then four with a face of no area on it) as STRUCTURE
                     at -100, beside the box whose corner twin the weld merges as BODY at -100
  fx_a_attributes    the dome with file normals, vertex colours and a second UV layer as DECK at -100 (the deckreduce= tag): the
                     custom normals dropped, colours and both UV layers blended at every new vertex
  fx_a_scaled        the dome on a node scaled (2, 1, 0.5) and turned, BODY at -100: the weld distance and the tolerance from
                     o.dimensions after transform_apply; an ellipsoid's unequal panels (the threshold search off a tie)
  fx_a_preserve      the dome as PRESERVE at -50: the Preserve line says "vertices added by dial -50%"
  fx_a_rowing        the rowing fixture's oars as OAR at -100 (slabs: welded, nothing to round - "none added: nothing to round") and
                     an eight-sided tube as its WHEEL at -100 (welded and marked; its smallest step is past the dial's end, none
                     added) before the wheel is clustered and spun
  fx_a_canvas        a bumpy 5 x 5 sheet as SAIL at -100 (rounded, then doubled and folded: the fold bands read the added mesh), a
                     dome as WINDOW at -100 and a six-sided one as FLIP at -100 (reversed at export after the pass)
  fx_a_needle        the dome with a needle face: one ring vertex carried twice 0.001 apart, a sliver triangle below and above it,
                     and a flat sheet of 100 vertices in the same part (ballast: at -100 the dial has room for every edge of the
                     dome). Both of a sliver's long edges are cut, the subdivide counts two cut edges that parallel as none and
                     leaves the face a pentagon for the n-gon triangulation
  fx_a_sheet         a bent strip of four panels whose every triangle is there twice on the same vertices, front and back
                     (every edge holds four faces: all hard, the outline rule on a grid), STRUCTURE at -100
Stage 3 (step (d), part d1: the frame every rig shares):
  fx_r_wheels        two tires thin along Y, an off-centre bolt joining the first (the 0.75 rule), a cube wheel (tied extents: axle X),
                     the tire listed twice; the wave rock (RootHull); a rudder also listed as preserve, a missing name in each set (the
                     WARNs); a body part named Mesh_Wheel_00 (the wheel group renamed Mesh_Wheel_00.001); an animated part joined
  fx_r_axis          the axle forced to Z; the wave on with a one-frame cycle (no RootHull)
  fx_r_wheel_centre  wheelcentre=area (2026-11-23): a three-bladed screw whose box centre lies 0.19 off its shaft, a fan of two
                     parts (the centroid over the whole cluster; the blade LISTED TWICE, weighed once), a main rotor of a
                     triangular plate (untouched: it keeps its hub)
  fx_r_wheel_centre_box the same model without the tag: every wheel bone at its box centre, no wheel centre line
  fx_r_wheel_centre_x the screw with the axle forced to X: the pivot keeps the box centre along X, the centroid across it
  fx_r_wheel_centre_z the same with the axle forced to Z (review 2026-11-23: no fixture had a Z axle under the tag)
  fx_r_wheel_centre_flat a wheel of one zero-area triangle: the WARNING, the box centre kept
  fx_r_wheel_group   wheelgroup=part (2026-12-14, a battering ram): two axles, each one part with both its wheels - 1.8 long, 0.52
                     across, 1.0 apart, so the 0.75 rule puts them on ONE hub -, the axle forced to X: a wheel each; the rear
                     axle LISTED TWICE (still one wheel); a tire with a bolt in its reach (apart under the tag: the trade)
  fx_r_wheel_group_off the same model without the tag: the axles on one hub, the bolt on its tire's, no wheel grouping line
  fx_r_wheel_group_auto the tag with the axle on AUTO (an axle part is thinnest ACROSS its axle: the first of the tied Y and Z);
                     every part's diameter its largest extent, as without the tag
  fx_r_wheel_group_len the tag, the axle forced to X, the front axle only 1.2 long: both axles carry 0.52 wheels, so under the
                     tag their diameters are equal (across X) and they turn alike; the tire (1.0) is the largest wheel
  fx_r_wheel_group_centre the tag beside wheelcentre=area and a Secondary wheel (the bolt): each part its own cluster, the
                     centroid per part, the bolt a wheel of its own that would carry no tread
  fx_r_wheel_group_z the tag with the axle forced to Z: a post standing 2.0 tall and 0.3 across beside a disc 0.5 across - across Z
                     the disc is the larger wheel and takes Wheel_00
  fx_links_wheel_group the tag on RIGID LINKS at the wheels' pace, the axle forced (Y): a return roller per side 0.4 long along
                     its axle and 0.24 across
  fx_r_tracks_wheel_group the tag on LIVE TRACKS with the axle forced (Y) and Secondary wheels: every lug a wheel of its own
                     (0.1 across its axle, 0.25 along it), the tail and steering wheels off the tread
  fx_r_tracks_centre, fx_r_tracks_hybrid_centre, fx_links_centre  wheelcentre=area on LIVE TRACKS (the nine carriers, the
                     conveyor's link bones, rigid links): the wheels the wrap bones copy each carry an off-centre shard in
                     their cluster, so the bone leaves its anchor's box centre - the wrap bones copy the wheel bones, the
                     tread's path reads the boxes
  fx_r_many          101 clusters (the last bone Wheel_100); a 0.1-wide wheel on the 0.05 length floor; a hundred tied sizes
  fx_r_wall          130 clusters: a finished rig past the 126-bone budget prints the *** WARNING (the bone-index wall)
  fx_r_missing_wheel a wheel name the scene has not: find()'s VEHICLE ERROR and exit in stage 3 (EXIT:3:)
Stage 3 (step (d), part d2: the sail, rigging on the sail, the flag):
  fx_r_sail          an upright canvas grid under the sail fold (all four bands; the quarter-height rise and drop), a sail part also a
                     wheel, a jib also a rudder, a burgee sail and flag, an animated sail part, rigging on the sail, a halyard rigging
                     and flag, missing sail and rigging names, a struck flag on the 0.3 floor, a wheel
  fx_r_flagfold      the flag hinged at its top (flagfold=-30|8), a missing flag name, rigging with no sail (stays on the body)
  fx_r_sail_single / fx_r_sail_rudder_single  fx_r_sail with the Sail row's, then the Rudder row's 2-sided box unticked (saildouble=off /
                     rudderdouble=off, 2026-12-18): the canvas left as authored, then the jib (sail AND rudder: a rudder's own mesh, under
                     the fold without the "Sail" group, so the Rudder box decides it)
  fx_e2_sail_curl_single  the curled sail with the Sail box unticked: the fold on a canvas the export does not double
  fx_f_sail_single / fx_f_rudder_single / fx_f_both_single / fx_f_global_single / fx_f_alone_single  stage 5's role exclusions with the
                     boxes unticked: one role left, both left, both left under the Double-sided switch (the rigging on the Sail bone
                     and the banner still doubled), and a model where nothing is left to double
  fx_f_twin_single / _single_add / _single_zero / fx_f_twin_ticked / fx_f_twin_rudder_single / fx_f_twin_shared_single / fx_f_twin_gap_single / fx_f_twin_material_single
                     a cloth modelled with BOTH sides under the unticked box: the back on its own vertices at the front's positions (a
                     weld tier's weld, and the ADD pass's, drop it: the WARNING; at dial 0 and with the box ticked none), on the
                     front's own vertices (the import keeps one of the two), 0.05 behind the front (both sides ship), and on
                     another material at the front's positions (a positive dial welds within a material: both sides ship, no line;
                     the ADD pass welds every vertex: the WARNING)
  fx_f_sail_flag_single  a part listed as sail AND flag under the fold, the Sail box unticked: the Flag bone's mesh stays doubled
The roll-back (rollback=<permille>|<frames>, 2026-12-28: the whole carriage rolls back and forward again in the Recoil clip):
  fx_roll_gun        the barrel's recoil and the roll, two wheels on the ground, a lead-in, the roll longer than the recoil
  fx_roll_short      the roll shorter than the recoil, one wheel, beside the wave rock (keyed on the body bone, RootRollBody), the model turned 27 degrees
  fx_roll_only       the roll with no barrel recoil and no wheel (the pivot below the trunnion), the deployed pose held, a lead-in
  fx_roll_only_forward / fx_roll_spin_off  the roll alone on wheels that Spin turns the other way, and with Spin off: the wheels roll by contact
  fx_roll_cradle     only a cradle marked: the gun rolls back from the cradle's span
  fx_roll_point / fx_roll_mortar  a zero-span tube and a round upright one: the warning
  fx_roll_lean       a tube raised 70 degrees: it rolls, level
  fx_roll_turret     the gun on a turret with a muzzle brake, a rotor beside the wheels
  fx_roll_broadside  the tube along the wheels' axle: the carriage slides, the wheels' turn is 0
  fx_roll_fast       three tube lengths in eight frames: the too-fast wheel warning
  fx_roll_tracks_roads / _rock  the conveyor's link bones under the carried body bone, also with wave rock
  fx_roll_deploy     recoil, roll and a Deploy clip together
  fx_roll_no_gun     no tube: the warning and the original bone hierarchy
  fx_roll_vertical   an upright tube: the warning, the recoil clip without a roll
  fx_roll_airborne   wheels above the ground band: the carriage rolls, no wheel turns
  fx_roll_long       400 frames and three tube lengths
  fx_roll_tracks_static / fx_roll_tracks  a tracked vehicle: the wheels and belts stay still
Stage 3 (step (d), part d3: the turret, the gun assembly, the trails):
  fx_r_turret        two turret parts, a gun on the turret with a muzzle brake and recoil (RecoilArm + Barrel), a trail arm, a trail of
                     three vertices and one of four coincident vertices (no bone for either)
  fx_r_cradle_only   a cradle and no tube (the span from the cradle; recoil on, no split), the gun on the body
  fx_r_vertical      an upright tube under recoil (the arc's axis from the fallback cross)
  fx_r_missing_turret / fx_r_missing_trail   find()'s exit in stage 3; fx_d_trail_frames (int(float("nan"))), fx_d_gun_pivot (float("x"))
  fx_r_turret also: the rock's RootHull under the turret, gun and trail; a turret part also a wheel; the brake also a gun, a mantlet gun and
                     cradle (the de-duplication); the three-vertex trail first (the arm is Trail_01)
  fx_r_spike         a three-vertex muzzle brake and no gun under recoil (fewer than 4 tube points: the defaults)
  fx_r_gunpoint      a tube of four coincident vertices under recoil (no GUNSPAN line, a zero span: the stage 3 warning, no arm and no
                     Recoil clip; until 2026-11-07 stage 4 died dividing by the zero radius, DIES:4:)
  fx_r_pivot_end     the pivot at the muzzle under recoil (the bore from the breech->muzzle span; until 2026-11-07 from gc ~ muzzle, a
                     float32 residue - the script defect fixed that day)
  fx_r_pivot_end_raise / fx_r_pivot_end_lower: a muzzle pivot with +/-45 degrees of deploy; the full bore defines the lift
                     (review of PR #258: the collapsed trunnion->muzzle vector reversed elevation and the clearance warning)
  fx_r_recoil_buried the breech clearance's WARNING: the trunnion at the breech, 45 degrees of lift and a 0.75 stroke on a 4-unit tube
                     put the breech 1.22 below the hull's floor (the raised muzzle-pivot fixture also takes the warning)
  fx_r_tracks_fallback  LIVE tracks (no tracksStatic) on the wheeled rig: an 8-vertex belt has no link pitch, so the tread takes the
                     carrier-blend fallback - its vertex groups were created from a SET (random order per run until 2026-11-06); the
                     drill dumps it twice and holds the runs equal; the C# models it (BlenderVehicleRig.Tread.cs, 2026-11-16)
  fx_d_tracks_along_y  fx_r_tracks_fallback turned a quarter turn by the Orientation dial (2026-12-26, the Sd.Kfz. 251/22: a
                     half-track whose hull imports along Y): the belt is then 0.2 along X and 4 along Y, the tread rig reads x as
                     the band's travel, and the script refuses the track by name - its death in stage 3, the C#'s the same line
  fx_r_tracks_wide   the same rig with the belt 5 across and 4 long (both tracks of a short, wide hull in one part): wider than
                     long, and NOT refused, because its wheels stand 3.2 apart along X and 2.4 across
  fx_r_tracks_roads  LIVE tracks on a running gear the 8-vertex belt never meets: a ribbon belt wrapped round a sprocket and an idler
                     (dense arcs: the wrap bands MEASURED on eight or more vertices), under two road wheels below the belt's centre
                     (their under-bands measured, the WrapGF / WrapGR weights), past a return roller above it (the upper-rear
                     slope) - so the three ramp regions hold vertices; no station on the straights, so still no link pitch; one
                     wheel on the other side (the side filter)
  fx_r_tracks_tail / fx_links_tail  the Secondary wheel role (secwheels=, 2026-12-06): a tail wheel behind the track (the Mk I's) and, on the
                     ribbon belt, a half-track's front wheel before it - the rearmost and frontmost wheels on the track's side, kept
                     out of its sprocket, idler, road and return wheels (the "secondary wheels" line) and spun as ordinary wheels;
                     the conveyor's carriers and the rigid links; fx_r_tracks_tail_static the static tracks' geometric carriers
  fx_r_tracks_inverted  the 8-vertex belt wound inside-out under Fix inside-out: the tread's island of polygons is REVERSED
  fx_r_tracks_double / fx_r_tracks_insideout / fx_r_tracks_twosided / fx_r_tracks_roads_double  the finishing passes with a moving tread,
                     whose mesh holds polygons after its subdivision: Double-sided (the shell of a polygon mesh), Fix inside-out (its
                     islands), a Two-sided sheet beside it (the tread's loop triangles in the tree), and both passes on the ribbon belt
  fx_links_pace      rigid links under treadpace=wheels (the recipe's treadFollowWheels, 2026-12-07): the loop in the whole number of
                     spin cycles nearest the drive wheel's rim travel, where the speed dial counts quarter molded links
  fx_links_roller / fx_r_tracks_hybrid_roller  a return roller per side whose top lies under the line between its neighbours' band
                     tops, on rigid links (at the wheels' pace) and on the conveyor: left out of the belt path (it made a loop of links round itself)
  fx_links_pace_rock rigid links at the wheels' pace under a wave rock twice as long as the belt's circuit: the loop run twice over the clip
  fx_links_cat / fx_links_cat_seams / fx_links_cat_textured / fx_links_cat_cells / fx_links_cat_flat / fx_links_cat_ribbon  THE
                     CATERPILLAR DIAL ON RIGID LINKS (2026-12-24): the template link is triangulated, welded and collapsed laid flat, then
                     copied round the loop. A molded belt at 60 (a link of 64 vertices), the same belt as a file with seams and its own
                     normals (the weld merges the seams), the same belt with UVs, vertex colours and two materials (the weld within each
                     material, the collapse's blend of both layers, every copy's corners), a belt of 30 links of two cells (each cell's
                     link cut on its own), the plain belt of fx_links at 50
                     (merged links, one cell), and a ribbon at 90 (a link of at most eight vertices, not above the target's floor: no collapse)
  fx_links_count / fx_links_count_wall / fx_links_count_cells / fx_links_count_cat / fx_links_count_layers /
  fx_links_count_sparse / fx_links_count_nopitch
                     LINKS PER TRACK (the recipe's treadLinkCount, 2026-12-25 - treadlinks=<n>): the plain belt of fx_links (120 molded
                     links) cut into 40 by the count; the count above the bone wall (200: merged, with the warning); 12 links at Tread
                     detail 2 (two cells per link); 40 links under the Caterpillar dial; a belt of TWO SMOOTH LAYERS with stations
                     only at the bends and a half step apart (the half-track's shape: nothing to measure, a centre line that zigzags)
                     cut into 24 - and into 52 (_sparse: links shorter than the band's faces, so most hold no face centre; the
                     review's case); the 8-vertex belt of fx_r_tracks_fallback cut into 12
  fx_r_tracks_hybrid_cat  the dial on the conveyor: the log says it is not applied, the GLB is fx_r_tracks_hybrid's
  fx_links_cat_nopitch  the dial under Rigid links on the 8-vertex belt of fx_r_tracks_fallback: no link pitch, so no link to cut -
                     the carrier fallback, and the log says the dial is not applied
  fx_links_pace_asymmetric two different carrier diameters: each road wheel follows its own belt's keyed advance
  fx_links_road_short  a small wheel under the track's centre that does not reach the band: left out of the belt path like the roller
  fx_r_tracks_hybrid the rigid-links fixtures' pitched belts (120 stations: a link pitch IS found) on the conveyor, no treadmode: the
                     link cells - a bone per wrap cell, a shuttle bone per straight run, the nine carriers removed; the cell
                     clamp; every link bone keyed on every frame along the measured path
  fx_r_tracks_recoil the same live tracks with a tube along x under recoil 8 units BELOW them: the recoil sign test read the module-level
                     _tc the track loops had rebound to the last track's centre; the arc's pivot is R (= slide / tan 3 deg) above the
                     bore, so the sign flips once the tracks' centre is more than R above the tube - here it is, and the old script
                     kicked the muzzle TOWARD the target (2026-10-19; fixed 2026-11-06, the tube centre travels in recoil_geom)
  fx_x_default_names_dir / fx_x_shroud_names_dir / fx_x_window_names_dir: directory names in reduce tags print their caught error
  fx_d_dial_before_tag_names / fx_x_tag_before_bad_names: an earlier error wins over a later non-UTF-8 tagged names file
  fx_d_pos_names_utf8 / fx_x_tag_names_utf8: native decode death/exit; the C# model explicitly leaves decoding to Blender
  fx_r_names_ws / fx_r_names_bom   a names file line wrapped in \\x1c..\\x1f (stripped) / starting with a BOM (kept: the exit)
  fx_d_names_empty / fx_d_names_dir / fx_d_dial_before_names   open("") / open(a directory) / a dial dying before a later names file
  fx_r_flat_sail     a zero-height sail taking the 1e-6 fold-height clamp, all rigging missing, flagfold=| taking its defaults
Stage 3 (step (d), part d4: the rotors):
  fx_r_rotor         a main rotor of a tilted, animated 16-sided mast hub (numpy's cov and eigh on a real cloud) and two blades, the hub also a
                     wheel and a blade also a turret part (the later bones win); a three-part tail fan trimmed yaw 12.5, pitch -7.25;
                     a skid wheel; the wave rock on (RootHull carries every cluster)
  fx_r_rotor_forced  the main axle forced to X (the wheels' override, a wheel beside it), the tail forced to Z: the tail bone's in-disc
                     direction falls back to +Y, the yaw trim leaves Z as it is and the pitch has no axis ((0, 0, 1) x Z is zero)
  fx_r_rotor_centred two unit-cube blades tied on their distance to the mean (the first is the hub; three equal eigenvalues), the tail
                     fan right above the model's centre (no boom direction: the axle (0, 1, 0))
  fx_r_missing_rotor a tail rotor name the scene has not: find()'s exit in stage 3
  fx_r_rotor_point   a main rotor whose hub (listed second, strictly nearest the mean) is ONE vertex: np.cov gives NaN, eigh raises,
                     and the script's except takes the axis of least spread of the parts' centres; no tail rotor
  fx_r_tail_only     a tail rotor and no main rotor
Stage 3 (step (d), part d5: the oars):
  fx_r_oars          two oar parts, three raked oars per bank (a pole, a blade and an oarlock ring below the min span, three islands
                     clustered into one oar) and one raked the other way (its PC1 opposite: the sign alignment), no roll, the pivot
                     at 30 %; a missing oar name (the WARN); one part also a wheel
  fx_r_oars_roll     ONE part with oars on both banks, listed twice (its islands twice: the roll rotates them twice), roll 25,
                     pivot 60, length 150, its node 1e-7 off the identity (stage 1 still leaves an identity world: measured)
  fx_r_oars_odd      exactly vertical oars on one bank (the cross axis (1, 0, 0), a zero rake, the pivot snapped to a vertex) and only
                     ring-sized islands on the other (no pole direction: the bank skipped, its vertices in no group); pivot 120 and
                     length 10 clamp to 95 and 25
  fx_r_oars_ghost    an oar list naming only a part the scene has not: no recovery line, 0 oars from 0 parts
  fx_r_oars_yhull    fx_r_oars turned a quarter turn (quarter_turn: the same bits): the hull along Y, so the banks split along X -
                     the same rake, pivot distances and count as fx_r_oars; a missing oar name
  fx_r_oars_yhull_roll  fx_r_oars_roll turned (listed twice too): the roll's outboard axis and bank sign, the pivot and the length
                     on the X beam; the stroke keyed with a sweep, dip, lift and rake
  fx_r_oars_roll_keyed  fx_r_oars_yhull_roll's twin along X: the same banks unturned, the same dials, no node offset (oar_twins.py)
  fx_r_oars_roll_wave   that model with the wave on, the dial on Auto: the oars read the hull along X (4.00 long without its
                     oars), the rock measures every part and says Y longer - one dial, two rules, both lines required
  fx_r_oars_yhull_odd   fx_r_oars_odd turned: vertical oars (the pivot snapped to a vertex by its X distance), the other bank rings
  fx_r_oars_forced_y the turned banks beside a hull whose box is longer along X: the 'Hull length axis' dial (Y) decides; one oar
                     exactly across the hull (no component along it): its pivot on its axis, not snapped
  fx_r_oars_forced_x the banks of fx_r_oars beside a hull whose box is longer along Y: the dial (X) decides
  fx_r_oars_alone    the banks of fx_r_oars and no other part: no hull to measure, X as before (the banks' own box is longer along Y)
  fx_r_oars_centre, fx_r_oars_yhull_centre  a ring exactly on the beam centre between two mirrored banks: the +1 bank's, on both hulls
  fx_r_oars_args     argument variant: the roll "nan" (no roll), the pivot "nan" (max(0, nan) = 0) and the length "inf" (300)
  fx_r_oars_split    the shafts (poles + rings) and the blades in two parts: every cluster spans both (each part's own inverse
                     and skin under the roll and the length); a one-vertex island far out (no scatter: PC1 stops at (1, 0.3, 0.1));
                     two exactly vertical ring stubs placed in eps units beside a vertical pole - one in the neighbouring grid cell
                     but farther than eps (rejected), one merged with it across the next cell boundary
  fx_r_oars_inf      the roll "inf": angle_wrap_rad gives NaN, every rewritten coordinate NaN, and stage 4 dies inverting a NaN bone
                     matrix (DIES:4:); the C# leaves stage 3 to Blender by name - a NaN's sign bit follows each compiler's operand order
  fx_r_tail_args     argument variant: the tail axis "x" (upper(): forced X), the trim yaw "-inf" and pitch "nan" (a NaN axle the
                     normalize zeroes; align_roll on a zero vector)
Stage 4 (step (e), part e1: the Spin action, the wheels, the rock):
  fx_e_rock          the rock forced about X, turned by a 30-degree heading, rolling twice and pitching three times at a 45-degree
                     phase over 24 frames while the Spin's 15 repeat twice (the shared clip); four wheels
  fx_e_speeds        argument variant: static tracks (the rearmost wheel per side the idler), road wheels between, the road speed
                     1.5 and the idler speed 0.5 as the Lab never writes them (no symmetry snap off 1); an animated part and no
                     rock (only the last frame_set's evaluation moves it)
  fx_e_rockdefault   argument variant: the rock on with its frames blank (rock_frames = the Spin's frames), forced about Y
  fx_e_ground        a long flat hull pitched by the rock and a small wheel just above the undeformed ground band: after the rock's
                     frame_set the bounds are the DEFORMED meshes', the band drops below every wheel and all three keep the dial
  fx_e_groundeval / fx_e_groundeval_dense / fx_e_groundeval_off
                     a final rock sample at rest while the evaluated hull remains tilted from frame_set; normal and two-frame
                     clips leave all wheels airborne (the small wheel keeps -360, not -960 degrees); a no-rock control still rolls
  fx_e_rock2         heading 0, four pitch cycles at phase 0.01: four samples share the clip's last frame, each replacing its key
                     (value + float(delta)), and the wheels' frame_set leaves the hull at that key; the hull longer along Y (the
                     auto roll axis Y); the rock repeating 3 times. The replaced key equals the last sample here and on every
                     fixture: the angles pass angle_wrap_rad's float32 (multiples of pi's ulp), so the delta is exact
  fx_e_rock3         the rock with no wheels (no frame_set after it), the auto axis turned by a 15-degree heading
  (no fixture for the rock past 1,000,000 samples or 100,000 frames: Blender samples every one of them - a 200,000-frame rock took
  40 minutes in the dump)
  fx_e_long          argument variant: a Spin of 200,000 frames - left to Blender by name
Stage 4 e2:
  fx_e2_rowing / fx_e2_rowing_still   mirrored strokes with lift/rake; shared rock period and wheels, or no frame_set at all
  fx_e2_stances      a reversed 360-degree curl with sag .98 about a Y yard, a folding flag, different Furl endpoints and a wheel
  fx_e2_sail_strike / fx_e2_sail_curl  sail-only strike or 180-degree draped curl; explicit raised Spin holds
  fx_e2_flag_flying / fx_e2_flag_fold flag-only flying or folding stances; the latter evaluated by a wheel's frame_set
  fx_e2_banner_flying / _fold / _alone / _stances / _insideout  the Banner role (banners=, 2026-12-15): a streamer ("Wimpel") marked Banner
                     beside the flag part, on the Banner bone, a mesh of its own, doubled at export. ALWAYS SHOWN since 2026-12-26
                     (no bannerhide=on): the Banner bone a child of the body bone, keyed in no clip, out of the flags' box and
                     hinge - beside a flag struck through Spin, beside a folding flag (hinged at the flag's own top), with no flag
                     at all (no Flag bone, no Furl clip) and beside a curled sail. Each also lists the flag part (the node the
                     older fixtures named "Banner", marked Flag) under the Banner role too - it stays a flag - and a Banner name
                     the scene has not (the flags' WARN). _insideout runs Fix inside-out: Mesh_Banner is left out of it like Mesh_Flag
  fx_e2_banner_alone_fold / fx_e2_banner_sail  the always-shown banner where the flags' dials have nothing to act on: Fold mode
                     with no flag (no Flag bone, no fold axis, no Furl clip - the wheel still evaluates Spin), and a curled sail
                     with no flag (the Furl clip is the sail's alone: its stance line names no flags)
  fx_e2_banner_flying_hide / _fold_hide / _alone_hide / _stances_hide  the same models under bannerHide (bannerhide=on, the Deploy
                     section's "Hide banners while moving"): the Banner bone a child of the Flag bone with its head and tail -
                     in the flags' box and hinge, struck through Spin, folded, alone (a Flag bone with no vertex of its own)
                     and beside a curled sail, as every banner recipe was rigged before 2026-12-26
  fx_e2_action_names source Spin and Furl actions collide with both authored names (the .001 actions are purged)
  fx_e2_clamps       argument variant: blank fold frames, NaN curl (30 degrees), infinite sag (1, drape capped at .98)
  fx_e2_missing      missing sail and flag names make WARNs, no Furl action and an empty Spin
Argument variants (recipes_exit, post-edited by --exits): fx_r_numeric_pct (the decimal above 0.5 whose rounding decides whether
  to weld); fx_d_sailfold_overflow (1e309 becomes infinity before int() raises); fx_d_unicode_fold (a Kawi digit accepted before
  the next dial raises ValueError)
  fx_x_turret_quote / fx_x_turret_space hold Python's quote choice and non-ASCII whitespace escapes in malformed-tag errors.
Exits and deaths (recipes_exit, keys renamed by --exits): fx_x_allignored (every part Ignored: the _guard crash), fx_x_bright (bright=1.5|x),
  fx_x_flagfold (flagfold=a|b), fx_x_defaultreduce (no '|'), fx_x_shroudreduce (a percent float() refuses), fx_x_gunreduce (likewise), fx_x_turretreduce (an infinite percent),
  fx_x_windowreduce (no '|'), fx_x_railingreduce (a nan percent), fx_x_chainreduce (an infinite percent), fx_x_deckreduce (no '|'), fx_x_secondariesreduce (a percent float() refuses), fx_x_caterpillarreduce (a nan percent), fx_x_merge_missing (a second model path that is not there); fx_d_frames (argv[7] "15.0": int() dies),
  fx_d_merge_offset (merge2 offset "a,0,0": float() dies), fx_d_names (a wheels file that is not there: namelist() dies)
"""
import json, math, os, sys
sys.stdout.reconfigure(encoding="utf-8")
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "riganim-drill"))
from riganim_fixtures import Rig, rigged, s4_cap_boundary   # noqa: E402


def recipe(out, key, src, parts, sub="recipes", **fields):
    r = {"srcFile": src, "outGlb": os.path.join(out, "models", key + "_Spin.glb").replace("\\", "/"), "frames": 15, "axisChoice": 0, "minVerts": 1, "degrees": -360.0,
         "parts": [dict({"name": n, "verts": 8, "role": role}, **extra) for n, role, extra in parts]}
    r.update(fields)
    os.makedirs(os.path.join(out, sub), exist_ok=True)
    with open(os.path.join(out, sub, key + ".json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(r, f, indent=1)
    print("FIXTURE\t%s" % key)


def icosahedron(r, name):
    """A 12-vertex icosahedron: the importer's bone-shape signature (12/42/162/642 vertices, near-cubic extents)."""
    t = (1.0 + math.sqrt(5.0)) / 2.0
    raw = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
    pos = [(x / 2.0, y / 2.0, z / 2.0) for x, y, z in raw]
    idx = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1]
    prim = {"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3")}, "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False)}
    r.meshes.append({"name": name, "primitives": [prim]})
    return len(r.meshes) - 1


def box_split(r, name, materials):
    """A unit box of 24 vertices - four per face, as a glTF with per-face UVs carries it - with the first three faces on
    materials[0] and the last three on materials[1] (two primitives)."""
    faces = [((0, 0, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0)), ((0, 0, 1), (0, 1, 1), (1, 1, 1), (1, 0, 1)), ((0, 0, 0), (0, 0, 1), (1, 0, 1), (1, 0, 0)),
             ((0, 1, 0), (1, 1, 0), (1, 1, 1), (0, 1, 1)), ((0, 0, 0), (0, 1, 0), (0, 1, 1), (0, 0, 1)), ((1, 0, 0), (1, 0, 1), (1, 1, 1), (1, 1, 0))]
    prims = []
    for half in (0, 1):
        pos = []; uv = []; idx = []
        for fi in range(3 * half, 3 * half + 3):
            base = len(pos)
            pos += [tuple(float(c) for c in v) for v in faces[fi]]
            uv += [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
            idx += [base, base + 1, base + 2, base, base + 2, base + 3]
        prims.append({"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(uv, "f", "VEC2", minmax=False)},
                      "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": materials[half]})
    r.meshes.append({"name": name, "primitives": prims})
    return len(r.meshes) - 1


def grid_seam(r, name, material, n=9):
    """An n x n heightfield (z = a bump) whose middle row of vertices is carried twice - the faces above the row use one
    copy, the faces below the other - a seam the weld closes; one material, per-vertex UVs."""
    import math as _m
    pos = []; uv = []
    def vert(i, j):
        x, y = i / (n - 1.0), j / (n - 1.0)
        return (x, y, 0.25 * _m.sin(3.0 * x) * _m.cos(2.0 * y))
    rows = []
    mid = n // 2
    for j in range(n):
        row = []
        for i in range(n):
            row.append(len(pos)); pos.append(vert(i, j)); uv.append((i / (n - 1.0), j / (n - 1.0)))
        rows.append(row)
    dup = []
    for i in range(n):
        dup.append(len(pos)); pos.append(vert(i, mid)); uv.append((i / (n - 1.0), mid / (n - 1.0)))
    idx = []
    for j in range(n - 1):
        for i in range(n - 1):
            a = rows[j][i]; b = rows[j][i + 1]; c = rows[j + 1][i + 1]; d = rows[j + 1][i]
            if j + 1 == mid: c = dup[i + 1]; d = dup[i]   # the faces below the seam row use the copies
            idx += [a, b, c, a, c, d]
    prim = {"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(uv, "f", "VEC2", minmax=False)},
            "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": material}
    r.meshes.append({"name": name, "primitives": [prim]})
    return len(r.meshes) - 1


def flat_grid(r, name, material, nx, ny, bump=0.0, mask=None, wound=None, nudge=None):
    """An (nx x ny)-vertex grid of two triangles per cell, z = bump * sin/cos (flat at 0); `mask(i, j)` keeps a cell or not;
    `wound(i, j, k)` winds triangle k (0 or 1) of a cell the other way; `nudge(i, j)` moves a vertex along y, in the plane."""
    import math as _m
    pos = []; uv = []; rows = []
    for j in range(ny):
        row = []
        for i in range(nx):
            x, y = i / (nx - 1.0), j / (ny - 1.0)
            row.append(len(pos)); pos.append((x, y if nudge is None else y + nudge(i, j), bump * _m.sin(5.0 * x) * _m.cos(4.0 * y))); uv.append((x, y))
        rows.append(row)
    idx = []
    for j in range(ny - 1):
        for i in range(nx - 1):
            if mask is not None and not mask(i, j):
                continue
            a = rows[j][i]; b = rows[j][i + 1]; c = rows[j + 1][i + 1]; d = rows[j + 1][i]
            for k, t in enumerate(((a, b, c), (a, c, d))):
                idx += [t[0], t[2], t[1]] if wound is not None and wound(i, j, k) else list(t)
    prim = {"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(uv, "f", "VEC2", minmax=False)},
            "indices": r.b.accessor(idx, "H" if len(pos) < 65536 else "I", "SCALAR", minmax=False), "material": material}
    r.meshes.append({"name": name, "primitives": [prim]})
    return len(r.meshes) - 1


def chunk_splice(r, material):
    """4,002 triangles: a right cell's collapse removes an edge queued for the left cell (PR #177 regression)."""
    pos = [(0, 0, 0), (1.5, 0, 0), (3, 0, 0), (1.5, 2, 0), (-10, 1, 0), (-10, -1, 0)]
    idx = [0, 1, 3, 1, 2, 3, 0, 2, 4, 0, 5, 2]
    for side in (-1, 1):
        for i in range(1999):
            x = side * (10 + i * .002); base = len(pos)
            pos += [(x, 10, 0), (x + .001, 10, 0), (x, 10.001, 0)]
            idx += [base, base + 1, base + 2]
    r.meshes.append({"name": "Shroud", "primitives": [{"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3")},
        "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": material}]})
    return len(r.meshes) - 1


def dome(r, name, materials, n=8, rings=3, extras=False):
    """A dome as a model cut too far carries it (glTF y up, radius 1): `rings` rings of n flat panels closing in a fan at the
    top, on materials[0] - every ring's first vertex carried twice (the UV seam column) and the apex once per panel, as a glTF
    with per-vertex UVs has them; and a flat brim around its foot out to radius 1.4 on materials[1] with vertices of its own:
    75 degrees to the lowest panels at 3 rings, a hard edge. extras: file normals, vertex colours and a second UV layer."""
    pos = []; uv = []; idx = []; rows = []
    for k in range(rings):
        a = math.radians(90.0 * k / rings); rad = math.cos(a); y = math.sin(a)
        row = []
        for i in range(n + 1):
            t = 2 * math.pi * (i % n) / n
            row.append(len(pos)); pos.append((rad * math.cos(t), y, rad * math.sin(t))); uv.append((i / float(n), k / float(rings)))
        rows.append(row)
    for k in range(rings - 1):
        for i in range(n):
            a, b, c, d = rows[k][i], rows[k][i + 1], rows[k + 1][i + 1], rows[k + 1][i]
            idx += [a, c, b, a, d, c]
    for i in range(n):
        apex = len(pos); pos.append((0.0, 1.0, 0.0)); uv.append(((i + 0.5) / n, 1.0))
        idx += [rows[-1][i], apex, rows[-1][i + 1]]
    attrs = {"POSITION": r.b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(uv, "f", "VEC2", minmax=False)}
    if extras:
        count = len(pos)
        attrs["NORMAL"] = r.b.accessor([_norm((p[0], 0.5, p[2])) for p in pos], "f", "VEC3", minmax=False)
        attrs["COLOR_0"] = r.b.accessor([(i / float(count - 1), .5, .25, 1.0) for i in range(count)], "f", "VEC4", minmax=False)
        attrs["TEXCOORD_1"] = r.b.accessor([(i / 7.0, 1.0 - i / float(count - 1)) for i in range(count)], "f", "VEC2", minmax=False)
    prims = [{"attributes": attrs, "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": materials[0]}]
    bpos = []; buv = []; bidx = []
    for rad in (1.0, 1.4):
        for i in range(n):
            t = 2 * math.pi * i / n
            bpos.append((rad * math.cos(t), 0.0, rad * math.sin(t))); buv.append((0.5 + 0.3 * rad * math.cos(t), 0.5 + 0.3 * rad * math.sin(t)))
    for i in range(n):
        j = (i + 1) % n
        bidx += [i, n + j, n + i, i, j, n + j]
    prims.append({"attributes": {"POSITION": r.b.accessor(bpos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(buv, "f", "VEC2", minmax=False)},
                  "indices": r.b.accessor(bidx, "H", "SCALAR", minmax=False), "material": materials[1]})
    r.meshes.append({"name": name, "primitives": prims})
    return len(r.meshes) - 1


def dome_needle(r, name, material, n=8, gap=0.001, ballast=10):
    """The dome of 3 rings and an apex with shared vertices (no seam, no brim; glTF y up), and a NEEDLE: ring 1's first vertex
    is carried twice, `gap` apart along the ring - the panels on one side use one copy, those on the other side the other -
    and a sliver triangle joins the two below and above. A sliver's two long edges run up the dome side by side. Under the
    dome lies a flat sheet of ballast x ballast vertices in the same mesh: nothing on it rounds, and its vertices give a
    dial of -100 room for every edge of the dome."""
    pos = []; rows = []
    for k in range(3):
        a = math.radians(30.0 * k)
        rows.append([len(pos) + i for i in range(n)])
        pos += [(math.cos(a) * math.cos(2 * math.pi * i / n), math.sin(a), math.cos(a) * math.sin(2 * math.pi * i / n)) for i in range(n)]
    apex = len(pos); pos.append((0.0, 1.0, 0.0))
    q = rows[1][0]; x = len(pos); pos.append((pos[q][0], pos[q][1], pos[q][2] + gap))   # the twin, a step along the ring
    idx = []
    for k in range(2):
        for i in range(n):
            a, b, c, d = rows[k][i], rows[k][(i + 1) % n], rows[k + 1][(i + 1) % n], rows[k + 1][i]
            if i == 0:                       # the first column takes the twin where it meets ring 1's first vertex
                if k == 0: d = x
                else: a = x
            idx += [a, c, b, a, d, c]
    for i in range(n):
        idx += [rows[2][i], apex, rows[2][(i + 1) % n]]
    idx += [rows[0][0], q, x, q, rows[2][0], x]   # the two slivers
    base = len(pos)
    for j in range(ballast):
        for i in range(ballast):
            pos.append((-1.0 + 2.0 * i / (ballast - 1), -0.5, -1.0 + 2.0 * j / (ballast - 1)))
    for j in range(ballast - 1):
        for i in range(ballast - 1):
            a = base + j * ballast + i
            idx += [a, a + ballast, a + ballast + 1, a, a + ballast + 1, a + 1]
    return raw_mesh(r, name, material, pos, idx)


def doubled_sheet(r, name, material, columns=5, bend=20.0):
    """A strip of columns - 1 panels bent `bend` degrees at every column (glTF y up, radius 1), every triangle there twice on
    the SAME vertices: once facing out, once facing in."""
    pos = []
    for j in range(columns):
        a = math.radians(bend * j)
        pos += [(math.sin(a), 0.0, math.cos(a)), (math.sin(a), 1.0, math.cos(a))]
    idx = []
    for j in range(columns - 1):
        a, b, c, d = 2 * j, 2 * j + 2, 2 * j + 3, 2 * j + 1
        idx += [a, b, c, a, c, d]
    back = []
    for t in range(0, len(idx), 3):
        back += [idx[t], idx[t + 2], idx[t + 1]]
    return raw_mesh(r, name, material, pos, idx + back)


def book(r, name, material):
    """Three bent pages on one spine (glTF y up): the spine edge holds three faces, and a fourth of no area - a triangle of
    the spine's two ends and a point between them. Each page bends 25 degrees half way out."""
    pos = [(0.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.5, 0.0)]
    idx = []
    for j in range(3):
        a1 = math.radians(120.0 * j); a2 = a1 + math.radians(25.0); base = len(pos)
        pos += [(0.5 * math.cos(a1), 0.0, 0.5 * math.sin(a1)), (0.5 * math.cos(a1), 1.0, 0.5 * math.sin(a1)),
                (0.5 * math.cos(a1) + 0.5 * math.cos(a2), 0.0, 0.5 * math.sin(a1) + 0.5 * math.sin(a2)), (0.5 * math.cos(a1) + 0.5 * math.cos(a2), 1.0, 0.5 * math.sin(a1) + 0.5 * math.sin(a2))]
        idx += [0, base, base + 1, 0, base + 1, 1, base, base + 2, base + 3, base, base + 3, base + 1]
    idx += [0, 1, 2]
    return raw_mesh(r, name, material, pos, idx)


def box_with_double(r, name, material):
    """A unit box about the origin whose +x,-y,-z corner sits 5e-6 out along x, its twin at the true corner on an extra triangle: the WHEEL tier's
    weld (1e-5 of the part's size) merges the twin back, so the mesh's max x drops while its last evaluated bounds keep it."""
    pos = [(-0.5 + dx, -0.5 + dy, -0.5 + dz) for dx in (0.0, 1.0) for dy in (0.0, 1.0) for dz in (0.0, 1.0)]
    pos[4] = (0.500005, -0.5, -0.5)   # the corner 5e-6 out; the weld keeps the twin's position (index 8, measured) and the extreme goes
    pos.append((0.5, -0.5, -0.5))
    idx = [0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3, 8, 6, 5]
    prim = {"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3")}, "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": material}
    r.meshes.append({"name": name, "primitives": [prim]})
    return len(r.meshes) - 1


def can(r, name, materials, n=12, levels=(0.0, 0.4, 0.8, 1.2), radii=None, top=True, bottom=False, holes=(), inward=False, outline=None, normals=False):
    """An upright shell (glTF y up) on materials[0]: between each two `levels` a ring of n wall panels (two triangles each)
    around the outline - a circle of radius 1, or `outline`, n points (x, z) counter-clockwise (x towards z), scaled per
    level by `radii` - with every ring's first vertex carried twice (the UV seam column: u = k / n, v = the level's number
    over the last's). `top` / `bottom` close an end with a fan from the outline's mean point on materials[1]; `holes` leaves
    panels (ring, panel) out; `inward` winds every triangle the other way; `normals` gives the wall file normals tilted 45
    degrees up from the panels' own (so a corner that inherits a wall corner's normal data does not look straight up) and a
    vertex colour of its own on every vertex (red rising with the vertex's number)."""
    ring = outline if outline is not None else [(math.cos(2 * math.pi * k / n), math.sin(2 * math.pi * k / n)) for k in range(n)]
    pos = []; uv = []; idx = []; rows = []
    for j, y in enumerate(levels):
        sc = 1.0 if radii is None else radii[j]; pts = list(ring)
        row = []
        for k in range(n + 1):
            row.append(len(pos)); pos.append((sc * pts[k % n][0], y, sc * pts[k % n][1])); uv.append((k / float(n), j / float(len(levels) - 1)))
        rows.append(row)
    for j in range(len(levels) - 1):
        for k in range(n):
            if (j, k) in holes:
                continue
            a0, a1, b0, b1 = rows[j][k], rows[j][k + 1], rows[j + 1][k], rows[j + 1][k + 1]
            idx += [a0, b1, a1, a0, b0, b1]                  # outward for a counter-clockwise outline
    cap_pos = []; cap_uv = []; cap_idx = []
    for want, j in ((top, len(levels) - 1), (bottom, 0)):
        if not want:
            continue
        sc = 1.0 if radii is None else radii[j]; pts = list(ring)
        base = len(cap_pos); mx = sum(q[0] for q in pts) / n; mz = sum(q[1] for q in pts) / n
        for k in range(n):
            cap_pos.append((sc * pts[k][0], levels[j], sc * pts[k][1])); cap_uv.append((0.5 + 0.2 * pts[k][0], 0.5 + 0.2 * pts[k][1]))
        cap_pos.append((sc * mx, levels[j], sc * mz)); cap_uv.append((0.5, 0.5))
        for k in range(n):
            tri = (base + n, base + (k + 1) % n, base + k) if j else (base + n, base + k, base + (k + 1) % n)   # the top faces up, the bottom down
            cap_idx += list(tri)
    if inward:
        idx = [i for t in range(0, len(idx), 3) for i in (idx[t], idx[t + 2], idx[t + 1])]
        cap_idx = [i for t in range(0, len(cap_idx), 3) for i in (cap_idx[t], cap_idx[t + 2], cap_idx[t + 1])]
    wall_attrs = {"POSITION": r.b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(uv, "f", "VEC2", minmax=False)}
    if normals:
        wall_attrs["NORMAL"] = r.b.accessor([_norm((p[0], math.hypot(p[0], p[2]), p[2])) for p in pos], "f", "VEC3", minmax=False)
        wall_attrs["COLOR_0"] = r.b.accessor([(i / float(len(pos) - 1), .5, .25, 1.0) for i in range(len(pos))], "f", "VEC4", minmax=False)
    prims = [{"attributes": wall_attrs, "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": materials[0]}]
    if cap_idx:
        prims.append({"attributes": {"POSITION": r.b.accessor(cap_pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(cap_uv, "f", "VEC2", minmax=False)},
                      "indices": r.b.accessor(cap_idx, "H", "SCALAR", minmax=False), "material": materials[1]})
    r.meshes.append({"name": name, "primitives": prims})
    return len(r.meshes) - 1


def quad_shell(r, name, material, quads):
    """A mesh of flat quads on shared vertices (one per position; glTF y up; u = x / 3 + z / 30, v = y / 1.5): each quad is
    its four corners in order round it and the direction its face must look, and is wound to look that way."""
    index = {}; pos = []; uv = []; idx = []
    def vert(q):
        if q not in index:
            index[q] = len(pos); pos.append(q); uv.append((q[0] / 3.0 + q[2] / 30.0, q[1] / 1.5))
        return index[q]
    for p0, p1, p2, p3, out in quads:
        u = [p1[i] - p0[i] for i in range(3)]; v = [p2[i] - p0[i] for i in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        a, b, c, d = (vert(q) for q in ((p0, p1, p2, p3) if sum(n[i] * out[i] for i in range(3)) > 0 else (p0, p3, p2, p1)))
        idx += [a, b, c, a, c, d]
    prim = {"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor(uv, "f", "VEC2", minmax=False)},
            "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": material}
    r.meshes.append({"name": name, "primitives": [prim]})
    return len(r.meshes) - 1


def raw_mesh(r, name, material, pos, idx, normals=None):
    """A mesh of the given glTF positions and triangle indices (one primitive); `normals` adds the file's own, one per vertex."""
    prim = {"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3")}, "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": material}
    if normals is not None:
        prim["attributes"]["NORMAL"] = r.b.accessor(normals, "f", "VEC3", minmax=False)
    r.meshes.append({"name": name, "primitives": [prim]})
    return len(r.meshes) - 1


def screw(r, name, material, blades=3, radius=1.0, hub=0.2, thick=0.1, start=20.0):
    """A screw about glTF Z (Blender's Y): a square hub, `hub` wide and `thick` deep, centred on the origin, and `blades` flat
    blades of two unequal triangles each, the first `start` degrees from +X. The shape maps onto itself under a turn of
    360 / blades degrees about Z, so its surface centroid lies on Z; with an odd count its box is NOT centred there (3 blades of
    radius 1 from 20 degrees: the box centre at x 0.087, y -0.171, which is 0.19 off the shaft - off on BOTH axes, where a first
    blade at 90 degrees would leave the box centred in x and hide a defect along it)."""
    h = hub / 2.0; t = thick / 2.0
    pos = [(-h, -h, -t), (h, -h, -t), (h, h, -t), (-h, h, -t), (-h, -h, t), (h, -h, t), (h, h, t), (-h, h, t)]
    idx = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7]
    for b in range(blades):
        a = math.radians(start + 360.0 * b / blades); ca, sa = math.cos(a), math.sin(a)
        base = len(pos)
        for rad, off, z in ((h, -0.08, 0.0), (h, 0.08, 0.0), (radius, 0.0, 0.02), (radius * 0.6, 0.3, 0.02)):
            pos.append((rad * ca - off * sa, rad * sa + off * ca, z))
        idx += [base, base + 1, base + 2, base + 1, base + 3, base + 2]
    return raw_mesh(r, name, material, pos, idx)


def ring_hub(r, name, material, radius, height, n=16):
    """A hub: two rings of n vertices (glTF y up) joined by a band of quads, open at both ends."""
    pos = [(radius * math.cos(2 * math.pi * i / n), y, radius * math.sin(2 * math.pi * i / n)) for y in (0.0, height) for i in range(n)]
    idx = []
    for i in range(n):
        j = (i + 1) % n
        idx += [i, j, n + j, i, n + j, n + i]
    return raw_mesh(r, name, material, pos, idx)


def _slab(pos, idx, c, ax, ay, az):
    base = len(pos)
    pos += [tuple(c[i] + sx * ax[i] + sy * ay[i] + sz * az[i] for i in range(3)) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    idx += [base + i for i in [0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3]]


def _norm(v):
    l = math.sqrt(sum(x * x for x in v)); return tuple(x / l for x in v)


def _cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def quarter_turn(pos):
    """The positions turned +90 degrees about Blender's Z (glTF y): Blender (x, y) -> (-y, x), glTF (x, y, z) -> (z, y, -x). A
    swap and a negation: every coordinate keeps its bits, so a turned fixture is its twin exactly, with the hull along Y."""
    return [(z, y, -x) for x, y, z in pos]


def oar_bank(r, name, material, oars, parts=("pole", "blade", "ring"), turn=False):
    """One mesh of oars, each three islands: a pole, a blade at its outboard end and a small ring at the oarlock (glTF y up; a
    bank's side is -z for Blender +y). oars = [(x, side, rake, lift, vertical)]. turn: quarter_turn - the bank of a hull along Y."""
    pos = []; idx = []
    for x, side, rake, lift, vertical in oars:
        lock = (x, 1.25, -side * 0.875)   # dyadic sizes below: an axis-aligned pole's float32 mean is exact, its PC1 exactly the axis
        d = (0.0, 1.0, 0.0) if vertical else _norm((rake, -lift, -side * 1.0))
        a = _norm(_cross(d, (0.0, 0.0, 1.0) if vertical else (0.0, 1.0, 0.0))); b = _cross(a, d)
        mul = lambda v, s: tuple(t * s for t in v)
        if "pole" in parts: _slab(pos, idx, tuple(lock[i] + d[i] * 0.75 for i in range(3)), mul(d, 1.5), mul(a, 0.03125), mul(b, 0.03125))
        if "blade" in parts: _slab(pos, idx, tuple(lock[i] + d[i] * 2.25 for i in range(3)), mul(d, 0.25), mul(a, 0.125), mul(b, 0.0078125))
        if "ring" in parts: _slab(pos, idx, lock, (0.015625, 0.0, 0.0), (0.0, 0.015625, 0.0), (0.0, 0.0, 0.015625))
    return raw_mesh(r, name, material, quarter_turn(pos) if turn else pos, idx)


def oar_rings(r, name, material, rings, turn=False):
    """Only ring-sized islands (below the oar min span): [(x, side)]."""
    pos = []; idx = []
    for x, side in rings:
        _slab(pos, idx, (x, 1.25, -side * 0.875), (0.015625, 0.0, 0.0), (0.0, 0.015625, 0.0), (0.0, 0.0, 0.015625))
    return raw_mesh(r, name, material, quarter_turn(pos) if turn else pos, idx)


def boxes_in_one(r, name, material, count):
    """One primitive of `count` separate boxes (loose parts of one mesh)."""
    pos = []; idx = []
    box = [0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3]
    for k in range(count):
        base = len(pos)
        pos += [(3.0 * k + dx, dy, dz) for dx in (0.0, 1.0) for dy in (0.0, 1.0) for dz in (0.0, 1.0)]
        idx += [base + i for i in box]
    prim = {"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": r.b.accessor([(0.25, 0.5)] * len(pos), "f", "VEC2", minmax=False)},
            "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": material}
    r.meshes.append({"name": name, "primitives": [prim]})
    return len(r.meshes) - 1


def tracked_roads(out, models, key="fx_r_tracks_roads", lugs=False, tail=False, gun=False, **fields):
    """fx_r_tracks_roads: a ribbon belt round a sprocket, two road wheels, an idler and under a return roller (glTF: x forward, y up, z the side).
    `lugs` gives the sprocket, the idler and the first and last road wheel - the four wheels the tread's wrap bones copy - a
    small off-centre shard each, marked Wheel: it joins its wheel's cluster and pulls the cluster's surface centroid off the
    anchor's box centre (the wheel centre fixtures). The return roller and the far side's wheel carry none."""
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, 0.5, -0.5), material=ma), scale=[2.0, 0.6, 1.0])
    parts = [("Hull", 0, {})]
    if gun:
        r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[1.0, 1.5, -.125], scale=[4.0, .25, .25])
        parts.append(("Tube", 7, {}))
    # name, x, y (up), diameter, side
    wheels = (("Sprocket", 1.5, 0.9, 0.7, 1.2), ("Idler", -1.5, 0.9, 0.6, 1.2), ("RoadF", 1.3, 0.3, 0.4, 1.2), ("RoadR", -1.3, 0.3, 0.4, 1.2),
              ("Roller", 0.0, 1.1, 0.3, 1.2), ("Other", 0.0, 0.4, 0.5, -1.2))
    if tail:   # marked Secondary wheel (29): a steering tail wheel behind the belt (the Mk I's) and a half-track's front wheel before it,
        # the rearmost and the frontmost wheel on the belt's side
        wheels += (("Tail", -2.6, 0.3, 0.9, 1.2), ("Steer", 2.7, 0.3, 0.6, 1.2))  # the tail is larger than the sprocket
    for name, x, y, d, side in wheels:
        r.node(name, mesh=r.mesh(name, at=(-0.5, -0.5, -0.5), material=ma), translation=[x, y, side], scale=[d, d, 0.25])
        parts.append((name, 29 if name in ("Tail", "Steer") else 1, {}))
        if lugs and name in ("Sprocket", "Idler", "RoadF", "RoadR"):   # the four wheels the tread's wrap bones copy
            r.node(name + "Lug", mesh=r.mesh(name + "Lug", at=(-0.5, -0.5, -0.5), material=ma), translation=[x + 0.12, y + 0.08, side], scale=[0.1, 0.1, 0.25])
            parts.append((name + "Lug", 1, {}))
    path = []
    def arc(cx, cy, rad, a0, a1, step):
        n = int(round(abs(a1 - a0) / step))
        for i in range(n + 1):
            a = math.radians(a0 + (a1 - a0) * i / n)
            path.append((cx + rad * math.cos(a), cy + rad * math.sin(a)))
    arc(1.5, 0.9, 0.45, 90.0, -90.0, 7.5)       # round the sprocket, top to bottom
    arc(1.3, 0.3, 0.25, 0.0, -90.0, 5.0)        # under the first road wheel
    arc(-1.3, 0.3, 0.25, -90.0, -180.0, 5.0)    # under the last road wheel
    arc(-1.5, 0.9, 0.40, 270.0, 90.0, 7.5)      # round the idler, bottom to top
    pos = [(x, y, 1.25 + w) for x, y in path for w in (-0.1, 0.1)]
    idx = []
    for j in range(len(path)):
        k = (j + 1) % len(path)
        a, b, c, d = 2 * j, 2 * j + 1, 2 * k + 1, 2 * k
        idx += [a, b, c, a, c, d]
    r.node("Belt", mesh=raw_mesh(r, "Belt", ma, pos, idx)); parts.append(("Belt", 6, {}))
    recipe(out, key, r.write(models, key), parts, **fields)


def rigid_tread_fixtures(out, models):
    """A pitched, closed belt (not the eight-vertex carrier fallback), with and without auxiliary roles."""
    for key, trails in (("fx_links", 0), ("fx_links_dense", 70), ("fx_links_tight", 108),
                        ("fx_links_full", 120), ("fx_links_fallback", 108), ("fx_r_tracks_hybrid", 0),
                        ("fx_r_tracks_hybrid_centre", 0), ("fx_links_centre", 0), ("fx_links_tail", 0),
                        ("fx_links_pace", 0), ("fx_links_roller", 0), ("fx_r_tracks_hybrid_roller", 0),
                        ("fx_links_pace_rock", 0), ("fx_links_road_short", 0), ("fx_links_pace_asymmetric", 0),
                        ("fx_links_wheel_group", 0), ("fx_links_cat", 0), ("fx_links_cat_flat", 0), ("fx_links_cat_ribbon", 0),
                        ("fx_links_cat_seams", 0), ("fx_links_cat_cells", 0), ("fx_links_cat_textured", 0), ("fx_r_tracks_hybrid_cat", 0),
                        ("fx_links_count", 0), ("fx_links_count_wall", 0), ("fx_links_count_cells", 0), ("fx_links_count_cat", 0),
                        ("fx_links_count_layers", 0), ("fx_links_count_sparse", 0)):
        centre = key.endswith("_centre")   # wheelcentre=area on live tracks: each wheel gets an off-centre shard in its cluster
        asymmetric = key == "fx_links_pace_asymmetric"
        r = Rig(); ma = r.material("Steel")
        r.node("Hull", mesh=r.mesh("Hull", at=(-2, .7, -.8), material=ma), scale=[4, 1, 1.6])
        parts = [("Hull", 0, {})]
        for i, (x, side) in enumerate(((-1.5, -1.1), (1.5, -1.1), (-1.5, 1.1), (1.5, 1.1))):
            rad = .375 if asymmetric and side < 0 else .5
            pos = [(x + rad * math.cos(2 * math.pi * j / 32), .6 + rad * math.sin(2 * math.pi * j / 32), side + w)
                   for w in (-.1, .1) for j in range(32)]
            idx = []
            for j in range(32):
                k = (j + 1) % 32
                idx += [j, k, k + 32, j, k + 32, j + 32]
            name = "W%d" % i
            r.node(name, mesh=raw_mesh(r, name, ma, pos, idx)); parts.append((name, 1, {}))
            if key == "fx_links_tail" and x < 0:   # a tail wheel behind each belt, marked Secondary wheel (29): the rearmost on its side
                tpos = [(-3.0 + .4 * math.cos(2 * math.pi * j / 32), .4 + .4 * math.sin(2 * math.pi * j / 32), side + w)
                        for w in (-.1, .1) for j in range(32)]
                r.node("Tail%d" % i, mesh=raw_mesh(r, "Tail%d" % i, ma, tpos, idx)); parts.append(("Tail%d" % i, 29, {}))
            if centre:
                r.node(name + "Lug", mesh=r.mesh(name + "Lug", at=(-.5, -.5, -.5), material=ma), translation=[x + .2, .7, side], scale=[.15, .15, .2])
                parts.append((name + "Lug", 1, {}))
        if asymmetric:
            for i, side in enumerate((-1.1, 1.1)):
                road = [(.2 * math.cos(2 * math.pi * j / 32), .2 + .2 * math.sin(2 * math.pi * j / 32), side + w)
                        for w in (-.1, .1) for j in range(32)]
                name = "Road%d" % i
                r.node(name, mesh=raw_mesh(r, name, ma, road, idx))
                parts.append((name, 1, {}))
        if key.endswith("_roller"):
            # a return roller per side whose top (0.92 and the belt's stand-off) lies under the line between the two wheels'
            # band tops (1.15): the belt cannot bear on it, the path passes over it (2026-12-07, the T-28's outer rollers)
            for i, side in enumerate((-1.1, 1.1)):
                rpos = [(.12 * math.cos(2 * math.pi * j / 32), .8 + .12 * math.sin(2 * math.pi * j / 32), side + w)
                        for w in (-.1, .1) for j in range(32)]
                r.node("Roller%d" % i, mesh=raw_mesh(r, "Roller%d" % i, ma, rpos, idx)); parts.append(("Roller%d" % i, 1, {}))
        if key == "fx_links_wheel_group":
            # wheelgroup=part on rigid links (2026-12-14): the roller of fx_links_roller made 0.4 long along its axle (0.24 across) -
            # under the tag with the axle forced its diameter is 0.24, by its largest extent 0.4
            for i, side in enumerate((-1.1, 1.1)):
                rpos = [(.12 * math.cos(2 * math.pi * j / 32), .8 + .12 * math.sin(2 * math.pi * j / 32), side + w)
                        for w in (-.2, .2) for j in range(32)]
                r.node("Roller%d" % i, mesh=raw_mesh(r, "Roller%d" % i, ma, rpos, idx)); parts.append(("Roller%d" % i, 1, {}))
        if key == "fx_links_road_short":
            # a small wheel per side under the track's centre (0.6) whose rim (0.35) stays above the band (0.05): the belt does not
            # reach it, the path passes under it (review, 2026-12-08: it made the roller's loop of links from below)
            for i, side in enumerate((-1.1, 1.1)):
                rpos = [(.15 * math.cos(2 * math.pi * j / 32), .5 + .15 * math.sin(2 * math.pi * j / 32), side + w)
                        for w in (-.1, .1) for j in range(32)]
                r.node("Short%d" % i, mesh=raw_mesh(r, "Short%d" % i, ma, rpos, idx)); parts.append(("Short%d" % i, 1, {}))
        # THE CATERPILLAR DIAL (2026-12-24): fx_links_cat / fx_links_cat_seams carry a MOLDED belt - 240 stations in groups of
        # eight at uneven steps, three of each eight raised into a cleat, and a ring of eight vertices with a ridge along the outer
        # face: a link with something for the collapse to choose from (the bone wall merges its links to 60 of 64 vertices).
        # fx_links_cat_cells has that ring at 30 even stations: 30 links, which the wall leaves two cells each. fx_links_cat_ribbon
        # is a ribbon of one sheet at 80 stations: a link of at most eight vertices, not above the dial's floor of 8.
        molded = key in ("fx_links_cat", "fx_links_cat_seams", "fx_links_cat_textured")
        ridged = molded or key == "fx_links_cat_cells"
        radius = .55; length = 6 + 2 * math.pi * radius; stations = 240 if molded else 30 if key == "fx_links_cat_cells" else 80 if key == "fx_links_cat_ribbon" else 120
        ring = ((-.025, -.1), (.025, -.1), (.04, -.033), (.04, .033), (.025, .1), (-.025, .1), (-.025, .033), (-.025, -.033)) if ridged \
            else ((0.0, -.1), (0.0, .1)) if key == "fx_links_cat_ribbon" else ((-.025, -.1), (.025, -.1), (.025, .1), (-.025, .1))
        nr = len(ring)
        for side, name in ((-1.1, "BeltL"), (1.1, "BeltR")):
            if key == "fx_links_fallback" and name == "BeltR":
                # No measurable pitch: nine legacy carriers survive beside the other track's six links.
                r.node(name, mesh=r.mesh(name, material=ma), translation=[-1.5, .02, side], scale=[3, .05, .2])
                parts.append((name, 6, {}))
                continue
            if key in ("fx_links_count_layers", "fx_links_count_sparse"):
                # LINKS PER TRACK on a band without links (2026-12-25, a half-track): TWO SMOOTH LAYERS, an inner band and an outer
                # pad, each a closed box section with stations only where the path bends (the two ends of each straight, seven
                # along each wrap), the outer layer's a half step further along. The bottom run holds no vertex between its ends,
                # so there is no link to measure; the two layers' vertices fall into different path samples, so the centre line
                # zigzags between them.
                arc = [math.pi * radius * k / 8.0 for k in range(1, 8)]
                slist = [0.0, 3.0] + [3 + a for a in arc] + [3 + math.pi * radius, 6 + math.pi * radius] + [6 + math.pi * radius + a for a in arc]
                def place(s):
                    s = s % length
                    if s < 3:
                        return -1.5 + s, .6 - radius, 0.0, -1.0
                    if s < 3 + math.pi * radius:
                        a = -math.pi / 2 + (s - 3) / radius
                        return 1.5 + radius * math.cos(a), .6 + radius * math.sin(a), math.cos(a), math.sin(a)
                    if s < 6 + math.pi * radius:
                        return 1.5 - (s - 3 - math.pi * radius), .6 + radius, 0.0, 1.0
                    a = math.pi / 2 + (s - 6 - math.pi * radius) / radius
                    return -1.5 + radius * math.cos(a), .6 + radius * math.sin(a), math.cos(a), math.sin(a)
                pos = []; idx = []
                for lring, shift in ((((-.03, -.1), (.0, -.1), (.0, .1), (-.03, .1)), 0.0), (((.01, -.06), (.05, -.06), (.05, .06), (.01, .06)), .11)):
                    v0 = len(pos); ns = len(slist)
                    for s in slist:
                        x, y, nx, ny = place(s + shift)
                        pos += [(x + h * nx, y + h * ny, side + w) for h, w in lring]
                    for j in range(ns):
                        for q in range(4):
                            a, b = v0 + j * 4 + q, v0 + j * 4 + (q + 1) % 4
                            c, d = v0 + ((j + 1) % ns) * 4 + (q + 1) % 4, v0 + ((j + 1) % ns) * 4 + q
                            idx += [a, b, c, a, c, d]
                r.node(name, mesh=raw_mesh(r, name, ma, pos, idx)); parts.append((name, 6, {}))
                continue
            pos = []; idx = []
            for j in range(stations):
                s = j * length / stations
                if molded:
                    s = (j - j % 8 + (0, .5, 1.5, 2, 3.5, 5, 5.5, 7)[j % 8]) * length / stations
                cleat = .03 if molded and j % 8 in (2, 3, 4) else 0.0
                if s < 3:
                    x, y, nx, ny = -1.5 + s, .6 - radius, 0, -1
                elif s < 3 + math.pi * radius:
                    a = -math.pi / 2 + (s - 3) / radius
                    nx, ny = math.cos(a), math.sin(a); x, y = 1.5 + radius * nx, .6 + radius * ny
                elif s < 6 + math.pi * radius:
                    x, y, nx, ny = 1.5 - (s - 3 - math.pi * radius), .6 + radius, 0, 1
                else:
                    a = math.pi / 2 + (s - 6 - math.pi * radius) / radius
                    nx, ny = math.cos(a), math.sin(a); x, y = -1.5 + radius * nx, .6 + radius * ny
                pos += [(x + (h + (cleat if h > 0 else 0.0)) * nx, y + (h + (cleat if h > 0 else 0.0)) * ny, side + w) for h, w in ring]
            for j in range(stations):
                for q in range(nr if nr > 2 else 1):   # a ribbon is one sheet: its second side would be the first one reversed
                    a, b = j * nr + q, j * nr + (q + 1) % nr
                    c, d = ((j + 1) % stations) * nr + (q + 1) % nr, ((j + 1) % stations) * nr + q
                    idx += [a, b, c, a, c, d]
            if key == "fx_links_cat_textured":
                # the molded belt as a textured model carries it (review, 2026-12-24: no dialled link held UVs, colours or a second
                # material against Blender): TEXCOORD_0 and COLOR_0 on every vertex, and two primitives of two materials - the
                # outer face with its ridge in one, the rest in the other. The template link's weld runs within each material,
                # its collapse blends the UVs and colours, and every copy must carry them at its own corners.
                mb = r.material("Rubber", (0.15, 0.15, 0.15))
                attrs = {"POSITION": r.b.accessor(pos, "f", "VEC3"),
                         "TEXCOORD_0": r.b.accessor([(j / 8.0, q / float(nr)) for j in range(stations) for q in range(nr)], "f", "VEC2", minmax=False),
                         "COLOR_0": r.b.accessor([(0.2 + 0.1 * q, 0.5, 1.0 - 0.1 * q, 1.0) for j in range(stations) for q in range(nr)], "f", "VEC4", minmax=False)}
                outer = []; rest = []
                for j in range(stations):
                    for q in range(nr):
                        (outer if q in (1, 2, 3) else rest).extend(idx[(j * nr + q) * 6:(j * nr + q) * 6 + 6])
                r.meshes.append({"name": name, "primitives": [
                    {"attributes": dict(attrs), "indices": r.b.accessor(rest, "H", "SCALAR", minmax=False), "material": ma},
                    {"attributes": dict(attrs), "indices": r.b.accessor(outer, "H", "SCALAR", minmax=False), "material": mb}]})
                r.node(name, mesh=len(r.meshes) - 1); parts.append((name, 6, {}))
                continue
            if key == "fx_links_cat_seams":
                # the belt as a file with SEAMS and its own normals: every segment between two stations owns its vertices (the two
                # rings again), with a NORMAL accessor (Blender keeps the vertices apart, the normals as custom normals and writes
                # sharp_edge beside them) - the template link's weld merges the seams before the collapse
                spos = []; snrm = []; idx = []
                for j in range(stations):
                    k = (j + 1) % stations
                    spos += pos[j * nr:(j + 1) * nr] + pos[k * nr:(k + 1) * nr]
                    snrm += [(0.0, 0.0, 1.0 if w > 0 else -1.0) for h, w in ring] * 2
                    for q in range(nr):
                        a, b = j * 2 * nr + q, j * 2 * nr + (q + 1) % nr
                        idx += [a, b, b + nr, a, b + nr, a + nr]
                r.node(name, mesh=raw_mesh(r, name, ma, spos, idx, normals=snrm)); parts.append((name, 6, {}))
                continue
            r.node(name, mesh=raw_mesh(r, name, ma, pos, idx)); parts.append((name, 6, {}))
        for i in range(trails):
            name = "Trail%03d" % i
            r.node(name, mesh=r.mesh(name, size=.02, material=ma), translation=[0, 1 + i * .03, 0])
            parts.append((name, 10, {}))
        if key in ("fx_r_tracks_hybrid", "fx_r_tracks_hybrid_centre"):
            # the same pitched belts on the CONVEYOR (no treadmode): link bones on the wraps, shuttle bones on the straights -
            # a job of the stage comparison (recipes), not of the rigid-links check
            recipe(out, key, r.write(models, key), parts, frames=4, **({"wheelCentre": 1} if centre else {}))
            continue
        if key == "fx_links_centre":
            # rigid links under the wheel centre: a job of the stage comparison only (the rigid-links check keeps its five)
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, wheelCentre=1)
            continue
        if key == "fx_r_tracks_hybrid_roller":
            # the conveyor with the roller the belt cannot bear on: a job of the stage comparison
            recipe(out, key, r.write(models, key), parts, frames=4)
            continue
        if key == "fx_links_roller":
            # rigid links with that roller: a job of the stage comparison only. At the wheels' pace, which makes its circuit 12
            # frames where the dial's makes it 628 (the drill ran 1,801 s against a step limit of 1,800 with the long one)
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True)
            continue
        if key == "fx_links_pace_rock":
            # the wheels' pace under a wave rock longer than the belt's circuit (24 frames over 12): the belt runs the loop twice,
            # and the wheels roll against that (review, 2026-12-08)
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, waveEnabled=True, rockDegrees=3.0, rockFrames=24)
            continue
        if key == "fx_links_road_short":
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True)
            continue
        if key == "fx_links_wheel_group":
            # a job of the stage comparison only: the tag, the axle forced to Y, the wheels' pace
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, wheelGroup=1, axisChoice=2)
            continue
        if key in ("fx_links_pace", "fx_links_pace_asymmetric"):
            # rigid links at the wheels' pace (treadpace=wheels): a job of the stage comparison only
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True)
            continue
        if key in ("fx_links_cat", "fx_links_cat_seams", "fx_links_cat_cells", "fx_links_cat_textured"):
            # the Caterpillar dial at 60 on the ridged belts (_cells: two cells per link, each cell's template link cut on its own)
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, caterpillarReducePct=60.0)
            continue
        if key == "fx_links_cat_flat":
            # the dial at 50 on the plain belt of fx_links: 120 molded links merged to what the bone wall leaves, one cell each
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, caterpillarReducePct=50.0)
            continue
        if key == "fx_links_cat_ribbon":
            # the dial at 90 on a link of at most eight vertices: not above the target's floor of 8 - triangulated and welded, no collapse
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, caterpillarReducePct=90.0)
            continue
        if key == "fx_links_count":
            # Links per track over a measured link: the plain belt's 120 molded links cut into 40
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, treadCellsPerLink=1.0, treadLinkCount=40)
            continue
        if key == "fx_links_count_wall":
            # a count the bone wall cannot hold: merged to what it leaves, with the warning
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, treadCellsPerLink=1.0, treadLinkCount=200)
            continue
        if key == "fx_links_count_cells":
            # 12 links at Tread detail 2: two cells, so two bones and two templates, per link
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, treadCellsPerLink=2.0, treadLinkCount=12)
            continue
        if key == "fx_links_count_cat":
            # the counted link under the Caterpillar dial: the ground run's template is cut before it is copied
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, treadCellsPerLink=1.0, treadLinkCount=40, caterpillarReducePct=50.0)
            continue
        if key == "fx_links_count_layers":
            # the two smooth layers cut into 24 links: no measured link, the template from the middle of the ground run
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, treadCellsPerLink=1.0, treadLinkCount=24)
            continue
        if key == "fx_links_count_sparse":
            # the same band cut into 52: the bottom run's faces are an eighth of it long after the three subdivision passes, a
            # link a third of that - most links hold no face centre, and each is reached by the faces that span it
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4, treadFollowWheels=True, treadCellsPerLink=1.0, treadLinkCount=52)
            continue
        if key == "fx_r_tracks_hybrid_cat":
            # the dial on the CONVEYOR: said in the log, not applied - the GLB is fx_r_tracks_hybrid's
            recipe(out, key, r.write(models, key), parts, frames=4, caterpillarReducePct=40.0)
            continue
        if key == "fx_links_tail":
            # rigid links with a wheel behind each track: a job of the stage comparison only
            recipe(out, key, r.write(models, key), parts, treadMode=1, frames=4)
            continue
        recipe(out, key, r.write(models, key), parts, sub="recipes_rigid", treadMode=1, frames=4)


def two_sided_fixtures(out, models):
    """The Two-sided role (role 25, the twosided= tag) and the groups' Two-sided boxes (the same tag): ONE Tower mesh of five pieces along x, above a hull - a closed cube
    wound outward, a closed cube wound inside-out, one free-standing sheet, an authored pair (a quad and its reverse on
    their own vertices at the same positions), and a small sheet facing down in a WELL: left, doubled, doubled, kept,
    doubled. The Well (a Body part) is four walls 2 high around the small sheet and a cover 0.1 above it that stops 0.3
    to one side: no straight line from the sheet's back clears both the cover and a wall (past the cover's edge a ray
    climbs at most 0.1 in 0.24, a wall 3 away needs 2 in 3), so only the open-pocket test finds it - the air beside it,
    past the cover, sees the sky. blender_two_sided_check.py holds Blender's result to this description; the stage
    comparison holds the C# pass (BlenderVehicleRig.TwoSided.cs) to Blender's, rows and GLB bytes (2026-11-16)."""
    r = Rig(); ma = r.material("Steel")
    r.node("Hull", mesh=r.mesh("Hull", at=(-2, .7, -.8), material=ma), scale=[4, 1, 1.6])
    pos = []; idx = []
    def cube(cx, inward):
        base = len(pos); h = .3
        pos.extend((cx + sx * h, 3 + sy * h, sz * h) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1))
        quads = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]   # outward
        for a, b, c, d in quads:
            tris = [(a, b, c), (a, c, d)]
            for t in tris:
                idx.extend(base + i for i in (reversed(t) if inward else t))
    def quad(cx, both):
        for flip in ((False, True) if both else (False,)):
            base = len(pos); h = .3
            pos.extend([(cx - h, 3 - h, 0.0), (cx + h, 3 - h, 0.0), (cx + h, 3 + h, 0.0), (cx - h, 3 + h, 0.0)])
            for t in ((0, 1, 2), (0, 2, 3)):
                idx.extend(base + i for i in (reversed(t) if flip else t))
    cube(-3.0, False); cube(-1.0, True); quad(1.0, False); quad(3.0, True)
    base = len(pos); h = .1                                    # the sheet in the well: horizontal, wound to face DOWN
    pos.extend([(8 - h, 3.0, -h), (8 + h, 3.0, -h), (8 + h, 3.0, h), (8 - h, 3.0, h)])
    idx.extend(base + i for i in (0, 1, 2, 0, 2, 3))
    r.node("Tower", mesh=raw_mesh(r, "Tower", ma, pos, idx))
    wpos = []; widx = []
    def wquad(a, b, c, d):
        base = len(wpos); wpos.extend([a, b, c, d]); widx.extend(base + i for i in (0, 1, 2, 0, 2, 3))
    lo, hi = 2.8, 5.0
    wquad((5, lo, -1.2), (5, lo, 1.2), (5, hi, 1.2), (5, hi, -1.2)); wquad((11, lo, -1.2), (11, hi, -1.2), (11, hi, 1.2), (11, lo, 1.2))
    wquad((5, lo, -1.2), (5, hi, -1.2), (11, hi, -1.2), (11, lo, -1.2)); wquad((5, lo, 1.2), (11, lo, 1.2), (11, hi, 1.2), (5, hi, 1.2))
    wquad((7, 3.1, -1.0), (8.3, 3.1, -1.0), (8.3, 3.1, 1.0), (7, 3.1, 1.0))   # the cover
    r.node("Well", mesh=raw_mesh(r, "Well", ma, wpos, widx))
    tower = r.write(models, "fx_two_sided")
    recipe(out, "fx_two_sided", tower, [("Hull", 0, {}), ("Tower", 25, {}), ("Well", 0, {})], sub="recipes_twosided", frames=4)
    # TWO-SIDED AS A PROPERTY OF A GROUP (2026-12-03): the same Tower as a part of a group whose box is checked. It keeps
    # its role - the Structure names file, the Turret bone - and is named in the twosided= file as well, so the pass must
    # give the Tower above, face for face. (structureReducePct is 50 when a recipe has no key: 0 here, the dial is the
    # next fixture's.)
    recipe(out, "fx_two_sided_group", tower, [("Hull", 0, {}), ("Tower", 16, {}), ("Well", 0, {})], sub="recipes_twosided", frames=4, structureTwoSided=True, structureReducePct=0.0)
    recipe(out, "fx_two_sided_turret", tower, [("Hull", 0, {}), ("Tower", 2, {}), ("Well", 0, {})], sub="recipes_twosided", frames=4, turretTwoSided=True)
    # ...with BOTH facing switches on (review of PR 336: no fixture held the two exemptions the docs and the part list
    # promise). The inside-out fix would reverse the Tower's inside-out cube - judged about the Tower's own axis it faces
    # inward on every side - and the doubling would add an inset copy of every face: a two-sided mesh is left by both.
    recipe(out, "fx_two_sided_fix", tower, [("Hull", 0, {}), ("Tower", 16, {}), ("Well", 0, {})], sub="recipes_twosided", frames=4, structureTwoSided=True, structureReducePct=0.0,
           fixInsideOut=True, doubleSided=True)
    # SEVERAL two-sided meshes in one model, each from another kind of group (review of PR 336: every fixture had ONE target,
    # and a box usually names several): the Tower in a checked Structure group; a sheet in a checked Railing group at dial 50
    # (a SOUP tier: dissolve + collapse, then the pass); a sheet in a checked Default group at dial 0 (its name travels in the
    # twosided= file ALONE: the Default list is written only for an active dial); a dome in a checked Turret group at dial
    # -100 (the ADD pass, then the pass, on the Turret bone). The three stand far along x, off the Tower's rays.
    r = Rig(); ma = r.material("Steel"); mb = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2, .7, -.8), material=ma), scale=[4, 1, 1.6])
    r.node("Tower", mesh=raw_mesh(r, "Tower", ma, pos, idx)); r.node("Well", mesh=raw_mesh(r, "Well", ma, wpos, widx))
    r.node("Rail", mesh=flat_grid(r, "Rail", ma, 9, 9), translation=[40., 3., 0.])
    r.node("Loose", mesh=flat_grid(r, "Loose", ma, 5, 5, bump=0.05), translation=[60., 3., 0.])
    r.node("Cupola", mesh=dome(r, "Cupola", (ma, mb)), translation=[80., 3., 0.])
    recipe(out, "fx_two_sided_many", r.write(models, "fx_two_sided_many"),
           [("Hull", 0, {}), ("Tower", 16, {}), ("Well", 0, {}), ("Rail", 24, {}), ("Loose", 4, {}), ("Cupola", 2, {})], sub="recipes_twosided", frames=4,
           structureTwoSided=True, structureReducePct=0.0, railingTwoSided=True, railingReducePct=50.0, defaultTwoSided=True, turretTwoSided=True, turretReducePct=-100.0)
    # ...and with the group's dial active: the Structure tier cuts the part first, and the pass doubles what the cut left -
    # a free-standing bumpy sheet, every face of which shows its back
    r = Rig(); ma = r.material("Steel")
    r.node("Hull", mesh=r.mesh("Hull", at=(-2, .7, -.8), material=ma), scale=[4, 1, 1.6])
    r.node("Screen", mesh=flat_grid(r, "Screen", ma, 9, 9, bump=0.05), translation=[0., 3., 0.])
    recipe(out, "fx_two_sided_reduce", r.write(models, "fx_two_sided_reduce"), [("Hull", 0, {}), ("Screen", 16, {})], sub="recipes_twosided", frames=4, structureTwoSided=True, structureReducePct=50.0)
    # Skin keeps a bone-shape candidate through import. The flatten must still purge it when only the Default
    # checkbox selects it, while an explicit role protects the other sphere and the real sheet remains a target.
    r = Rig(); arm, _, _, skin, mat = rigged(r)
    for name, x in (("Icosphere.Helper", 3.0), ("Icosphere.Marked", 6.0)):
        mesh = icosahedron(r, name)
        prim = r.meshes[mesh]["primitives"][0]
        prim["material"] = mat
        prim["attributes"]["JOINTS_0"] = r.b.accessor([(0, 0, 0, 0)] * 12, "H", "VEC4", minmax=False)
        prim["attributes"]["WEIGHTS_0"] = r.b.accessor([(1, 0, 0, 0)] * 12, "f", "VEC4", minmax=False)
        r.node(name, arm, mesh=mesh, skin=skin, translation=[x, 0.0, 0.0])
    r.node("Icosphere.Sheet", mesh=flat_grid(r, "Sheet", mat, 5, 5), translation=[9.0, 0.0, 0.0])
    artifact = r.write(models, "fx_two_sided_artifact")
    recipe(out, "fx_two_sided_artifact", artifact,
           [("Body", 0, {}), ("Icosphere.Helper", 4, {}), ("Icosphere.Marked", 25, {}), ("Icosphere.Sheet", 4, {})],
           sub="recipes_twosided", frames=4, defaultTwoSided=True)
    # A static Caterpillar stays marked during flattening and reaches the reduction tier.
    recipe(out, "fx_c_caterpillar_artifact", artifact, [("Body", 0, {}), ("Icosphere.Marked", 6, {})],
           frames=4, spinEnabled=False, caterpillarReducePct=60.0)
    # THE GUN GROUP'S BOX (2026-12-03, user: "the gun should definitely be able to be 2 sided, but only on the inside of the
    # barrel which is visible from outside"): a hollow tube of ONE wall, wound outward, 6 long and 0.1 in radius - eight
    # panels a ring, eight rings from the muzzle (depths 0, .1, .2, .4, 1, 2, 3.5, 5, 6), closed at the breech by a fan and
    # open at the muzzle. Blender: the bore along +y from the breech at y 1.2 to the muzzle at y 7.2, the axis at z -1.05,
    # so the tube's lowest vertices (z -1.15) lie BELOW the hull's floor (z 0: the box spans 0..2). Under recoil the tube rides the Barrel
    # bone as a mesh of its own, and the breech clearance must still count it as the barrel and not as ground: counted as
    # ground it lowers the ground to itself, left out of the barrel it leaves no barrel to measure.
    # blender_two_sided_check.py derives which bore faces show their back from this description.
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", material=ma), scale=[2.0, 2.0, 2.0])
    tpos = []; tidx = []; rad = 0.1; depths = (0.0, 0.1, 0.2, 0.4, 1.0, 2.0, 3.5, 5.0, 6.0)
    for d in reversed(depths):                                  # ring 0 at the breech (glTF z -1.2), the last at the muzzle (z -7.2)
        tpos.extend((rad * math.cos(math.radians(45 * k)), -1.05 + rad * math.sin(math.radians(45 * k)), -7.2 + d) for k in range(8))
    for j in range(len(depths) - 1):
        for k in range(8):
            a0 = 8 * j + k; a1 = 8 * j + (k + 1) % 8; b0 = a0 + 8; b1 = a1 + 8   # a: nearer the breech, b: nearer the muzzle
            tidx.extend((a0, b1, a1, a0, b0, b1))
    cap = len(tpos); tpos.append((0.0, -1.05, -1.2))
    for k in range(8):
        tidx.extend((cap, k, (k + 1) % 8))
    for t in range(0, len(tidx), 3):                            # every triangle faces away from the axis (the cap: away from the muzzle)
        p0, p1, p2 = (tpos[i] for i in tidx[t:t + 3])
        u = [p1[i] - p0[i] for i in range(3)]; v = [p2[i] - p0[i] for i in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        c = [(p0[i] + p1[i] + p2[i]) / 3.0 for i in range(3)]
        out_dir = (0.0, 0.0, 1.0) if t >= 3 * 16 * (len(depths) - 1) else (c[0], c[1] + 1.05, 0.0)
        assert sum(n[i] * out_dir[i] for i in range(3)) > 0, "the tube fixture winds a triangle inward"
    r.node("Tube", mesh=raw_mesh(r, "Tube", ma, tpos, tidx))
    recipe(out, "fx_two_sided_gun", r.write(models, "fx_two_sided_gun"), [("Hull", 0, {}), ("Tube", 7, {})], sub="recipes_twosided", frames=4,
           gunTwoSided=True, recoilDist=0.25, gunPivot=0.0)
    # THE SECONDARIES GROUP (2026-12-03, role 28, the secondariesreduce= tag) with its box: a free-standing bumpy sheet in
    # the tier at dial 50 - a WELD tier cuts it first, the pass doubles every face the cut left, on the body bone
    r = Rig(); ma = r.material("Steel")
    r.node("Hull", mesh=r.mesh("Hull", at=(-2, .7, -.8), material=ma), scale=[4, 1, 1.6])
    r.node("Shield", mesh=flat_grid(r, "Shield", ma, 9, 9, bump=0.05), translation=[0., 3., 0.])
    recipe(out, "fx_two_sided_secondaries", r.write(models, "fx_two_sided_secondaries"), [("Hull", 0, {}), ("Shield", 28, {})], sub="recipes_twosided", frames=4,
           secondariesTwoSided=True, secondariesReducePct=50.0)
    # THE TURRET FLOOR (2026-12-03, user: "regarding turret, I think they should always be closed if it's detected they
    # are open on the underside so you won't see the deck"): seventeen Turret parts, 4 apart along x, one for each thing the
    # rule decides, under the Turret group's 2-sided box (blender_two_sided_check.py holds each to this list; every part
    # is a two-sided mesh of its own, Mesh___two__<name>). fx_turret_floor_off is the same model with the box OFF: the
    # parts join into the plain Mesh_Turret and NONE gets a floor (user 2026-12-04: "the turret floor should only be
    # applied when the option 2 walled is enabled"); its Pennant is the Two-sided part that gives the job its twosided= tag:
    #   Dome       open below, two ports in its second ring (from 0.4 up): the floor at their sill. Its wall carries file
    #              normals tilted 45 degrees and a colour per vertex: the floor takes none of the normals and ONE colour
    #   (Horseshoe's wall is Brass, every other wall Steel: a floor wears its OWN wall's material)
    #   Inside     the same without ports, wound inside-out: the floor a tenth up, and facing UP all the same
    #   Cup        open ABOVE, closed below: its ring is no underside
    #   Plate      a lid 0.05 high, open below: a flat plate, no underside
    #   Horseshoe  a U-shaped wall, open below: an outline no fan from its middle could fill - the ear clipping does
    #   Drain      closed above, narrowing to an opening of radius 0.3 below: under a quarter of its footprint box
    #   Box        closed all round: no ring
    #   Cracked    120 panels round, one panel of a ring 0.01 high missing (0.05 by 0.01): a crack, no opening to stay under
    #   LowPort    a port from 0.01 up, under a tenth of the height: the floor at its sill, the one level tried
    #   Forked     a box 3 by 3 that splits, from 0.3 up, into two prongs with a ledge between them, a port in one prong
    #              from 0.7: the cuts at the sill and halfway down are TWO outlines, the third - a tenth up - is one
    #   Arch       two legs under one roof: two openings underneath, each a third of the footprint - found open, but the
    #              other opening lies at the ring's own level, so there is no level to cut at: left open
    #   Tub        a ring wall open above AND below, no port (a gun tub): the open top lies in the upper half and is no
    #              port, so the floor is a tenth up - not a lid on the top rim
    #   TwoPorts   five levels, a port from 0.2 and another from 0.4: the floor at the sill of the LOWER one
    #   Split      the Forked's shape splitting from 0.5 with its port from 0.6: the cut at the sill is two outlines, the
    #              one HALFWAY down to a tenth is the floor
    #   Branched   two missing panels meet at one vertex; their forked boundary cannot set the sill
    #   Crossed    a positive-area outline that crosses itself; no valid floor
    #   Battery    ONE part of TWO shells (as a ripped battery of turrets is one mesh): a Steel can of radius 0.5 with a
    #              port from 0.4, and 2.4 beside it a Brass tub open above. Each shell gets its own floor, at its own
    #              height, cut from its own wall and in its own wall's material
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45)); mb = r.material("Paint", (0.3, 0.5, 0.7)); mc = r.material("Brass", (0.7, 0.6, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2, -3.0, -.8), material=ma), scale=[4, 1, 1.6])
    horseshoe = [(0, 0), (3, 0), (3, 3), (2, 3), (2, 1), (1, 1), (1, 3), (0, 3)]
    crossed = [(0, 0), (3, 0), (4, 2), (0, 4), (2, 1), (3, 4)]
    shapes = [("Dome", dict(holes=((1, 2), (1, 4)), normals=True)), ("Inside", dict(inward=True)), ("Cup", dict(levels=(0.0, 0.5, 1.0), top=False, bottom=True)),
              ("Plate", dict(levels=(0.0, 0.05))), ("Horseshoe", dict(n=8, levels=(0.0, 1.0), outline=[(x - 1.5, z - 1.5) for x, z in horseshoe])),
              ("Drain", dict(levels=(0.0, 0.5, 1.0), radii=(0.3, 1.0, 1.0))), ("Box", dict(levels=(0.0, 0.5, 1.0), bottom=True)),
              ("Cracked", dict(n=120, levels=(0.0, 0.3, 0.31, 0.8, 1.2), holes=((1, 5),))), ("LowPort", dict(levels=(0.0, 0.01, 0.5, 1.2), holes=((1, 3),))),
              ("Forked", None), ("Arch", None), ("Tub", dict(top=False)), ("TwoPorts", dict(levels=(0.0, 0.2, 0.4, 0.6, 1.2), holes=((1, 2), (2, 7)))),
              ("Split", None), ("Branched", dict(holes=((1, 2), (2, 3)))),
              ("Crossed", dict(n=6, top=False, outline=[(x - 2, z - 2) for x, z in crossed]))]
    def wall(x0, z0, x1, z1, y0, y1, out):                  # an upright quad over the ground line (x0, z0) - (x1, z1), about the outline's middle at 1.5
        return ((x0 - 1.5, y0, z0 - 1.5), (x1 - 1.5, y0, z1 - 1.5), (x1 - 1.5, y1, z1 - 1.5), (x0 - 1.5, y1, z0 - 1.5), out)
    def slab(x0, x1, y, out):                               # a level quad x0..x1 over the whole depth
        return ((x0 - 1.5, y, -1.5), (x1 - 1.5, y, -1.5), (x1 - 1.5, y, 1.5), (x0 - 1.5, y, 1.5), out)
    L, R, F, B, UP, DOWN = (-1, 0, 0), (1, 0, 0), (0, 0, -1), (0, 0, 1), (0, 1, 0), (0, -1, 0)
    def fork(split, port):                                  # a box 3 by 3 up to `split`, two prongs above it, a port from `port` to 1.2
        quads = [wall(x, 0, x + 1, 0, 0.0, split, F) for x in range(3)] + [wall(x, 3, x + 1, 3, 0.0, split, B) for x in range(3)]
        quads += [wall(0, 0, 0, 3, 0.0, split, L), wall(3, 0, 3, 3, 0.0, split, R), slab(1, 2, split, UP)]
        for x0, outer, inner in ((0, L, R), (2, R, L)):     # the prongs: x 0..1 and 2..3, three rings and a top each
            xo, xi = (x0, x0 + 1) if x0 == 0 else (x0 + 1, x0)
            for y0, y1 in ((split, port), (port, 1.2), (1.2, 1.5)):
                if not (x0 == 0 and y0 == port):
                    quads.append(wall(xo, 0, xo, 3, y0, y1, outer))   # (the first prong's outer wall has its port)
                quads += [wall(xi, 0, xi, 3, y0, y1, inner), wall(x0, 0, x0 + 1, 0, y0, y1, F), wall(x0, 3, x0 + 1, 3, y0, y1, B)]
            quads.append(slab(x0, x0 + 1, 1.5, UP))
        return quads
    forked = fork(0.3, 0.7); split = fork(0.5, 0.6)
    arch = []
    for x0, outer, inner in ((0, L, R), (2, R, L)):         # the legs: x 0..1 and 2..3 from the ground to 1
        xo, xi = (x0, x0 + 1) if x0 == 0 else (x0 + 1, x0)
        arch += [wall(xo, 0, xo, 3, 0.0, 1.0, outer), wall(xi, 0, xi, 3, 0.0, 1.0, inner), wall(x0, 0, x0 + 1, 0, 0.0, 1.0, F), wall(x0, 3, x0 + 1, 3, 0.0, 1.0, B)]
    arch += [slab(1, 2, 1.0, DOWN), wall(0, 0, 0, 3, 1.0, 1.5, L), wall(3, 0, 3, 3, 1.0, 1.5, R)]
    arch += [wall(x, 0, x + 1, 0, 1.0, 1.5, F) for x in range(3)] + [wall(x, 3, x + 1, 3, 1.0, 1.5, B) for x in range(3)] + [slab(x, x + 1, 1.5, UP) for x in range(3)]
    for i, (name, kw) in enumerate(shapes):
        mesh = (can(r, name, (mc if name == "Horseshoe" else ma, mb), **kw) if kw is not None else
                quad_shell(r, name, ma, {"Forked": forked, "Split": split, "Arch": arch}[name]))
        r.node(name, mesh=mesh, translation=[4.0 * i, 0.0, 0.0])
    def ring_at(dx, rad):
        return [(dx + rad * math.cos(2 * math.pi * k / 12), rad * math.sin(2 * math.pi * k / 12)) for k in range(12)]
    battery = can(r, "Battery", (ma, mb), outline=ring_at(-1.2, 0.5), holes=((1, 2),))
    tub = can(r, "BatteryTub", (mc, mb), outline=ring_at(1.2, 0.5), top=False)
    assert tub == len(r.meshes) - 1
    r.meshes[battery]["primitives"] += r.meshes[tub]["primitives"]; r.meshes.pop()      # one mesh, two shells
    shapes.append(("Battery", None))
    r.node("Battery", mesh=battery, translation=[4.0 * (len(shapes) - 1), 0.0, 0.0])
    r.node("Pennant", mesh=flat_grid(r, "Pennant", ma, 3, 3), translation=[-6.0, 3.0, 0.0])
    floor_model = r.write(models, "fx_turret_floor")
    recipe(out, "fx_turret_floor", floor_model, [("Hull", 0, {})] + [(name, 2, {}) for name, kw in shapes] + [("Pennant", 25, {})],
           sub="recipes_twosided", frames=4, turretTwoSided=True)
    recipe(out, "fx_turret_floor_off", floor_model, [("Hull", 0, {})] + [(name, 2, {}) for name, kw in shapes] + [("Pennant", 25, {})],
           sub="recipes_twosided", frames=4)
    # A whole-model ray bias used to jump through these closed solids and double their faces.
    # The thin slab also catches a bias based only on the face's edge length.
    for key, scale in (("fx_two_sided_small", [.001, .001, .001]), ("fx_two_sided_thin", [1., 1., .0001])):
        r = Rig(); ma = r.material("Steel")
        r.node("Closed", mesh=r.mesh("Closed", material=ma), scale=scale)
        r.node("Distant", mesh=r.mesh("Distant", material=ma), translation=[1000., 0., 0.])
        recipe(out, key, r.write(models, key), [("Closed", 25, {}), ("Distant", 0, {})], sub="recipes_twosided", frames=4)


def main(out):
    models = os.path.join(out, "models"); os.makedirs(models, exist_ok=True)
    # Non-24-fps direct FBX imports must stay on the C# route and match Blender's complete export, including key times.
    # Generate the same three cubes as HafModelLoaderTests, rather than a glTF round trip that resets the rate to 24.
    sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "fbx-drill"))
    from fbx_fps_fixtures import fixtures as fps_fixtures
    from fbx_fixtures import write_fbx
    for name, nodes in fps_fixtures():
        source = os.path.join(models, name + ".fbx").replace("\\", "/")
        write_fbx(source, 7400, nodes)
        recipe(out, "fx_fbx_" + name[7:], source, [("Cube", 1, {})])
    for count in (126, 127):
        source = s4_cap_boundary(os.path.join(out, "models"), count)
        recipe(out, "fx_fast_wall_%d" % count, source, [("Body", 0, {})], useSourceRig=True,
               boneParts=[{"name": "Leaf000", "role": 1, "verts": 1}])
    # the fast path's other branches (2026-11-16, its C# port): two bones spun about a FORCED axis, a positive turn; and its
    # refusals, each the script's exit 1 after its own line (recipes_exit: the argument edited after the Lab's builder) - a
    # spin bone the skeleton has not, an option that needs mesh parts (Flip), a second model
    fast_source = s4_cap_boundary(os.path.join(out, "models"), 126)
    two = [{"name": "Leaf000", "role": 1, "verts": 1}, {"name": "Leaf001", "role": 1, "verts": 1}]
    recipe(out, "fx_fast_two_x", fast_source, [("Body", 0, {})], useSourceRig=True, axisChoice=1, degrees=90.0, boneParts=two)
    for k in ("fx_x_fast_bone", "fx_x_fast_flip", "fx_x_fast_second"):
        recipe(out, k, fast_source, [("Body", 0, {})], sub="recipes_exit", useSourceRig=True, boneParts=two[:1])
    # rigfast ignores per-part placement: the file is never opened, even when it is missing.
    recipe(out, "fx_fast_missing_placement", fast_source, [("Body", 0, {})], sub="recipes_exit", useSourceRig=True, boneParts=two[:1])
    # two boxes under a turned root
    r = Rig(); m = r.material("Paint", (0.3, 0.5, 0.7)); root = r.node("Root", rotation=[0.0, 0.7071068, 0.0, 0.7071068])
    r.node("A", root, mesh=r.mesh("A", material=m)); r.node("B", root, mesh=r.mesh("B", at=(3.0, 0.0, 0.0), material=m), translation=[0.0, 2.0, 0.0])
    src = r.write(models, "fx_b_two_boxes")
    recipe(out, "fx_b_ignore", src, [("A", 0, {}), ("B", 3, {})])
    recipe(out, "fx_b_placement", src, [("A", 0, {"offset": {"x": 0.5, "y": -1.0, "z": 0.25}, "scale": {"x": 2.0, "y": 1.0, "z": 0.5}}), ("B", 0, {"scale": {"x": 0.0, "y": 1.0, "z": 1.0}}), ("Ghost", 0, {"offset": {"x": 1.0, "y": 0.0, "z": 0.0}})])
    recipe(out, "fx_b_orient", src, [("A", 0, {}), ("B", 0, {}), ("Ghost", 3, {})], modelRot={"x": 30.0, "y": 10.0, "z": -20.0})
    # two nodes instancing one mesh, one mirrored
    r = Rig(); m = r.material("Paint", (0.3, 0.5, 0.7)); shared = r.mesh("Shared", material=m)
    r.node("A", mesh=shared); r.node("B", mesh=shared, translation=[4.0, 0.0, 0.0], scale=[-1.0, 1.0, 1.0])
    shared_src = r.write(models, "fx_b_shared")
    recipe(out, "fx_b_shared", shared_src, [("A", 0, {}), ("B", 0, {})])
    # a second model
    r2 = Rig(); m2 = r2.material("Steel", (0.5, 0.5, 0.55)); root2 = r2.node("Root2", rotation=[0.0, 0.258819, 0.0, 0.9659258])
    r2.node("Gun", root2, mesh=r2.mesh("Gun", material=m2)); r2.node("Mount", root2, mesh=r2.mesh("Mount", at=(0.0, 2.0, 0.0), material=m2), translation=[1.0, 0.0, 0.0])
    r2.node("Helper", root2); r2.node("Icosphere", root2, mesh=icosahedron(r2, "Icosphere"))
    a2 = r2.anim("Swing"); r2.key(a2, 1, "rotation", [0.0, 0.5, 1.0], [(0.0, 0.0, 0.0, 1.0), (0.0, 0.258819, 0.0, 0.9659258), (0.0, 0.0, 0.0, 1.0)])
    second = r2.write(models, "fx_b_second")
    recipe(out, "fx_b_merge", src, [("A", 0, {}), ("B", 0, {})], srcFile2=second, model2Off={"x": 0.5, "y": 0.0, "z": 1.0}, model2Rot={"x": 0.0, "y": 0.0, "z": 30.0}, model2ScaleXYZ={"x": 2.0, "y": 1.0, "z": 1.0})
    # static tracks beside a second model that is mirrored, instanced and brightened on its own
    recipe(out, "fx_b_merge2", src, [("A", 6, {}), ("B", 0, {})], tracksStatic=True, srcFile2=shared_src, model2Off={"x": 0.0, "y": 3.0, "z": 0.0}, model2Bright=1.3)
    # the exits and deaths: plain recipes the --exits mode edits into the malformed shapes
    recipe(out, "fx_x_allignored", src, [("A", 3, {}), ("B", 3, {})], sub="recipes_exit")
    recipe(out, "fx_x_bright", src, [("A", 0, {}), ("B", 0, {})], sub="recipes_exit", model1Bright=1.5)
    for k in ("fx_x_flagfold", "fx_x_defaultreduce", "fx_x_shroudreduce", "fx_x_gunreduce", "fx_x_turretreduce", "fx_x_turret_quote", "fx_x_turret_space", "fx_x_windowreduce", "fx_x_railingreduce", "fx_x_chainreduce", "fx_x_deckreduce", "fx_x_secondariesreduce", "fx_x_caterpillarreduce", "fx_d_frames", "fx_d_names", "fx_d_infinite_count", "fx_d_nan_count", "fx_d_flagfold_infinite", "fx_d_reduce_before_names"):
        recipe(out, k, src, [("A", 0, {}), ("B", 0, {})], sub="recipes_exit")
    for k in ("fx_x_merge_missing", "fx_d_merge_offset"):
        recipe(out, k, src, [("A", 0, {}), ("B", 0, {})], sub="recipes_exit", srcFile2=second)
    # a skinned rig with a clip
    r = Rig(); rigged(r)
    recipe(out, "fx_b_skinned", r.write(models, "fx_b_skinned"), [("Body", 0, {})])
    # one mesh object of three loose boxes
    r = Rig(); m = r.material("Paint", (0.3, 0.5, 0.7)); r.node("Hull", mesh=boxes_in_one(r, "Hull", m, 3))
    recipe(out, "fx_b_single", r.write(models, "fx_b_single"), [("Hull", 0, {}), ("Hull.001", 1, {}), ("Hull.002", 0, {})])
    # Review counterexamples: names released by a helper purge must be available to the loose split.
    r = Rig(); m = r.material("Paint"); r.node("Hull", mesh=boxes_in_one(r, "Hull", m, 3)); r.node("Hull.001")
    recipe(out, "fx_b_reused_helper", r.write(models, "fx_b_reused_helper"), [("Hull", 0, {}), ("Hull.001", 0, {}), ("Hull.002", 0, {})])
    # The V2 marker is a rig_anim rule, absent from vehicle_rig's import.
    r = Rig(); rigged(r, arm_name="DeployArmV2")
    recipe(out, "fx_b_contract", r.write(models, "fx_b_contract"), [("Body", 0, {})])
    # Two files sharing action names still create distinct Blender action datablocks.
    r = Rig(); m = r.material("Paint"); n = r.node("First", mesh=r.mesh("First", material=m)); r.node("Other", mesh=r.mesh("Other", at=(3, 0, 0), material=m))
    anim = r.anim("Swing"); r.key(anim, n, "translation", [0, 1], [(0, 0, 0), (1, 0, 0)])
    recipe(out, "fx_b_merge_actions", r.write(models, "fx_b_merge_actions"), [("First", 0, {}), ("Other", 0, {})], srcFile2=second)
    # A deleted importer bone shape releases its object name before the second import.
    r = Rig(); rigged(r); primary_skin = r.write(models, "fx_b_first_skin")
    r = Rig(); rigged(r); second_skin = r.write(models, "fx_b_second_skin")
    recipe(out, "fx_b_merge_skinned", primary_skin, [("Body", 0, {})], srcFile2=second_skin)
    # A loose split with imported custom normals: the copied parts decode then re-encode through BMesh's spaces.
    r = Rig(); ma = r.material("Paint")
    pos = []; normals = []; idx = []
    for k in range(4):
        start = len(pos)
        pos += [(3.0 * k + 0.123, 0.019, 0.0), (3.0 * k + 1.124, 0.021, 0.007),
                (3.0 * k + 1.122, 1.017, 0.014), (3.0 * k + 0.127, 1.016, 0.011)]
        normals += [(0.2, -0.4, 0.8944272)] * 4
        idx += [start, start + 1, start + 2, start, start + 2, start + 3]
    r.meshes.append({"name": "Panels", "primitives": [{"attributes": {
        "POSITION": r.b.accessor(pos, "f", "VEC3"), "NORMAL": r.b.accessor(normals, "f", "VEC3", minmax=False)},
        "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": ma}]})
    r.node("Panels", mesh=0)
    recipe(out, "fx_b_split_normals", r.write(models, "fx_b_split_normals"), [("Panels", 0, {})])
    # ZERO-SUM FANS in copied parts (2026-12-21, the review of PR #400): a collinear triangle (a zero face normal) and a
    # flat fold (two faces with opposite normals over one smooth edge). Blender's separate re-encoded such a fan's
    # custom normal from an array it never set (HMS_Bellona.fbx: another GLB on every run); vehicle_rig.py's
    # separate_loose keeps the imported shorts. Through the glTF import the old separate gives other shorts on both parts
    # (measured), so a vehicle_rig.py back on the old separate fails this job against the C#, which copies them.
    r = Rig(); ma = r.material("Paint")
    pos = [(0.0, 0.0, 0.0), (1.0, 0.0, 0.02), (1.0, 1.0, 0.0), (0.0, 1.0, 0.03)]; idx = [0, 1, 2, 0, 2, 3]
    s = len(pos); pos += [(3.0, 0.0, 0.0), (3.5, 0.5, 0.0), (4.0, 1.0, 0.0)]; idx += [s, s + 1, s + 2]
    s = len(pos); pos += [(6.0, 0.0, 0.0), (7.0, 0.0, 0.0), (6.0, 1.0, 0.0), (6.0, 1.0, 0.0)]; idx += [s, s + 1, s + 2, s, s + 3, s + 1]
    normals = []
    for i in range(len(pos)):
        v = (0.1 * (i % 5) - 0.2, 0.3 - 0.07 * (i % 7), 1.0); ln = math.sqrt(sum(c * c for c in v)); normals.append(tuple(c / ln for c in v))
    r.meshes.append({"name": "Panels", "primitives": [{"attributes": {
        "POSITION": r.b.accessor(pos, "f", "VEC3"), "NORMAL": r.b.accessor(normals, "f", "VEC3", minmax=False)},
        "indices": r.b.accessor(idx, "H", "SCALAR", minmax=False), "material": ma}]})
    r.node("Panels", mesh=0)
    recipe(out, "fx_b_split_zero_fans", r.write(models, "fx_b_split_zero_fans"), [("Panels", 0, {})])
    # stage 2: the weld tiers
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Hull", mesh=box_split(r, "Hull", (ma, mb))); r.node("Other", mesh=r.mesh("Other", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_c_weld", r.write(models, "fx_c_weld"), [("Hull", 0, {}), ("Other", 0, {})], bodyReducePct=50.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Deck", mesh=grid_seam(r, "Deck", ma)); r.node("Other", mesh=r.mesh("Other", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_c_grid", r.write(models, "fx_c_grid"), [("Deck", 0, {}), ("Other", 16, {})], bodyReducePct=60.0, structureReducePct=0.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Deck", mesh=grid_seam(r, "Deck", ma, 11)); r.node("Fin", mesh=grid_seam(r, "Fin", ma, 7), translation=[0.0, 0.0, 2.0])
    r.node("Keel", mesh=grid_seam(r, "Keel", ma, 5), translation=[0.0, 0.0, -2.0]); r.node("Helm", mesh=grid_seam(r, "Helm", ma, 6), translation=[2.0, 0.0, 0.0])
    # a part holds ONE role, so a name reaches one tier; four tiers share the scene instead
    recipe(out, "fx_c_tiers", r.write(models, "fx_c_tiers"), [("Deck", 0, {}), ("Fin", 16, {}), ("Ghost", 16, {}), ("Keel", 21, {}), ("Helm", 18, {})],
           bodyReducePct=50.0, structureReducePct=30.0, detailReducePct=0.5, rudderReducePct=120.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Deck", mesh=grid_seam(r, "Deck", ma), scale=[2.0, 1.0, 0.5], rotation=[0.0, 0.258819, 0.0, 0.9659258])
    recipe(out, "fx_c_scaled", r.write(models, "fx_c_scaled"), [("Deck", 0, {})], bodyReducePct=60.0)
    # the DECK tier (2026-11-27): role 27, its names in the deckreduce= tag (sent because a part is marked); a WELD tier like BODY
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Deck", mesh=grid_seam(r, "Deck", ma)); r.node("Hull", mesh=box_split(r, "Hull", (ma, mb)), translation=[3.0, 0.0, 0.0])
    recipe(out, "fx_c_deck", r.write(models, "fx_c_deck"), [("Deck", 27, {}), ("Hull", 0, {})], deckReducePct=60.0, bodyReducePct=50.0)
    # the SECONDARIES tier (2026-12-03): role 28, its names in the secondariesreduce= tag (sent because a part is marked); a WELD
    # tier right after GUN - the Gun box beside it at 50 holds the order of the two lines
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Casemate", mesh=grid_seam(r, "Casemate", ma)); r.node("Tube", mesh=box_split(r, "Tube", (ma, mb)), translation=[3.0, 0.0, 0.0])
    r.node("Hull", mesh=r.mesh("Hull", material=ma), translation=[-4.0, 0.0, 0.0])
    recipe(out, "fx_c_secondaries", r.write(models, "fx_c_secondaries"), [("Casemate", 28, {}), ("Tube", 7, {}), ("Hull", 0, {})], secondariesReducePct=60.0, gunReducePct=50.0)
    # the CATERPILLAR tier (2026-12-24): STATIC tracks are hull geometry, so the Caterpillar dial (caterpillarreduce=<percent>, the
    # names at argv[10]) cuts them as a WELD tier, right after WHEEL - the Turret box behind it at 50 holds the order of the lines
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Band", mesh=grid_seam(r, "Band", ma)); r.node("Tower", mesh=box_split(r, "Tower", (ma, mb)), translation=[3.0, 0.0, 0.0])
    r.node("Hull", mesh=r.mesh("Hull", material=ma), translation=[-4.0, 0.0, 0.0])
    recipe(out, "fx_c_caterpillar_static", r.write(models, "fx_c_caterpillar_static"), [("Band", 6, {}), ("Tower", 2, {}), ("Hull", 0, {})], tracksStatic=True, caterpillarReducePct=60.0, turretReducePct=50.0)
    # the ADD pass (2026-12-02): a weld tier at a negative dial adds vertices and rounds the part
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.5, -1.0), size=2.0, material=ma)); r.node("Cupola", mesh=dome(r, "Cupola", (ma, mb)), translation=[0.0, 0.5, 0.0])
    recipe(out, "fx_a_dome", r.write(models, "fx_a_dome"), [("Hull", 0, {}), ("Cupola", 2, {})], turretReducePct=-100.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Hull", mesh=grid_seam(r, "Hull", ma), translation=[0.0, -2.0, 0.0]); r.node("Cupola", mesh=dome(r, "Cupola", (ma, mb)))
    r.node("Barrel", mesh=ring_hub(r, "Barrel", ma, 0.2, 1.5, n=8), translation=[2.0, 0.0, 0.0]); r.node("Mast", mesh=ring_hub(r, "Mast", ma, 0.1, 3.0, n=6), translation=[-2.0, 0.0, 0.0])
    r.node("Crate", mesh=box_split(r, "Crate", (ma, mb)), translation=[0.0, 0.0, 3.0]); r.node("Loose", mesh=dome(r, "Loose", (mb, ma), n=6, rings=2), translation=[0.0, 0.0, -3.0])
    recipe(out, "fx_a_tiers", r.write(models, "fx_a_tiers"), [("Hull", 0, {}), ("Cupola", 2, {}), ("Barrel", 7, {}), ("Mast", 21, {}), ("Crate", 16, {}), ("Loose", 4, {})],
           bodyReducePct=50.0, turretReducePct=-40.0, gunReducePct=-100.0, detailReducePct=-100.0, structureReducePct=-100.0, defaultReducePct=-60.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Funnel", mesh=ring_hub(r, "Funnel", ma, 1.0, 1.0, n=8)); r.node("Other", mesh=r.mesh("Other", at=(3.0, 0.0, 0.0), material=ma))
    r.node("Lid", mesh=dome(r, "Lid", (ma, mb)), translation=[-3.0, 0.0, 0.0])
    recipe(out, "fx_a_budget", r.write(models, "fx_a_budget"), [("Funnel", 0, {}), ("Other", 16, {}), ("Lid", 21, {})], bodyReducePct=-50.0, structureReducePct=0.0, detailReducePct=-10.0)
    r = Rig(); ma = r.material("Rope", (0.4, 0.3, 0.2)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    for i, nm in enumerate(("Net", "Stay", "Rail", "Cable")):
        r.node(nm, mesh=flat_grid(r, nm, ma, 5, 5, bump=0.1), translation=[2.0 * i, 0.0, 0.0])
    r.node("Trim", mesh=dome(r, "Trim", (ma, mb)), translation=[0.0, 0.0, 3.0]); r.node("Helm", mesh=dome(r, "Helm", (ma, mb), n=6, rings=2), translation=[3.0, 0.0, 3.0])
    r.node("Hull", mesh=r.mesh("Hull", at=(-4.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_a_rope", r.write(models, "fx_a_rope"), [("Net", 15, {}), ("Stay", 22, {}), ("Rail", 24, {}), ("Cable", 26, {}), ("Trim", 21, {}), ("Helm", 18, {}), ("Hull", 0, {})],
           riggingReducePct=-50.0, shroudReducePct=-50.0, railingReducePct=-50.0, chainReducePct=-50.0, detailReducePct=-0.5, rudderReducePct=-400.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Pages", mesh=book(r, "Pages", ma)); r.node("Tire", mesh=box_with_double(r, "Tire", ma), translation=[3.0, 0.0, 0.0])
    recipe(out, "fx_a_book", r.write(models, "fx_a_book"), [("Pages", 16, {}), ("Tire", 0, {})], structureReducePct=-100.0, bodyReducePct=-100.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Roof", mesh=dome(r, "Roof", (ma, mb), extras=True)); r.node("Hull", mesh=r.mesh("Hull", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_a_attributes", r.write(models, "fx_a_attributes"), [("Roof", 27, {}), ("Hull", 0, {})], deckReducePct=-100.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Blister", mesh=dome(r, "Blister", (ma, mb), n=10, rings=4), scale=[2.0, 1.0, 0.5], rotation=[0.0, 0.258819, 0.0, 0.9659258])
    recipe(out, "fx_a_scaled", r.write(models, "fx_a_scaled"), [("Blister", 0, {})], bodyReducePct=-100.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.5, -1.0), size=2.0, material=ma)); r.node("Relic", mesh=dome(r, "Relic", (ma, mb)), translation=[0.0, 0.5, 0.0])
    recipe(out, "fx_a_preserve", r.write(models, "fx_a_preserve"), [("Hull", 0, {}), ("Relic", 19, {})], preserveReducePct=-50.0)
    # the ADD pass on the roles the later stages read (2026-12-02, the review of the pass): oars and a wheel, a sail, a window, a Flip part
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2, 0, -1), material=ma), scale=[4, 1, 2])
    r.node("Oars", mesh=oar_bank(r, "Oars", ma, [(0, 1, .3, .2, False), (1.1, 1, -.2, .4, False), (.1, -1, .3, .2, False), (1.2, -1, -.2, .4, False)]))
    r.node("Wheel", mesh=ring_hub(r, "Wheel", ma, 0.5, 0.2, n=8), translation=[0, .2, 2], rotation=[0.7071068, 0.0, 0.0, 0.7071068])
    recipe(out, "fx_a_rowing", r.write(models, "fx_a_rowing"), [("Hull", 0, {}), ("Oars", 13, {}), ("Wheel", 1, {})], frames=15, oarFrames=24, oarSweepDeg=48, oarDipDeg=12,
           oarLiftDeg=15, oarRakeDeg=-20, oarReducePct=-100.0, wheelReducePct=-100.0)
    r = Rig(); ma = r.material("Canvas", (.7, .65, .5)); mb = r.material("Steel", (0.5, 0.5, 0.55))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2, 0, -1), material=ma), scale=[4, 1, 2])
    r.node("Canvas", mesh=flat_grid(r, "Canvas", ma, 5, 5, bump=0.15), translation=[-.5, 1, -1], scale=[1.0, 1.5, 2.0])
    r.node("Glass", mesh=dome(r, "Glass", (mb, ma)), translation=[3.0, 0.0, 0.0]); r.node("Patch", mesh=dome(r, "Patch", (mb, ma), n=6, rings=2), translation=[-3.0, 0.0, 0.0])
    recipe(out, "fx_a_canvas", r.write(models, "fx_a_canvas"), [("Hull", 0, {}), ("Canvas", 14, {}), ("Glass", 23, {}), ("Patch", 20, {})],
           sailFoldIdle=True, sailFoldFrames=7, sailFoldAngleDeg=180, sailFoldSag=.5, sailReducePct=-100.0, windowReducePct=-100.0, flipReducePct=-100.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Cupola", mesh=dome_needle(r, "Cupola", ma)); r.node("Hull", mesh=r.mesh("Hull", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_a_needle", r.write(models, "fx_a_needle"), [("Cupola", 2, {}), ("Hull", 0, {})], turretReducePct=-100.0)
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Screen", mesh=doubled_sheet(r, "Screen", ma)); r.node("Hull", mesh=r.mesh("Hull", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_a_sheet", r.write(models, "fx_a_sheet"), [("Screen", 16, {}), ("Hull", 0, {})], structureReducePct=-100.0)
    # the soup tiers: the limited dissolve, the n-gon triangulation, the chunked path
    r = Rig(); ma = r.material("Rope", (0.4, 0.3, 0.2))
    r.node("Net", mesh=flat_grid(r, "Net", ma, 6, 6)); r.node("Other", mesh=r.mesh("Other", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_c_soup_flat", r.write(models, "fx_c_soup_flat"), [("Net", 15, {}), ("Other", 0, {})], riggingReducePct=90.0)
    r = Rig(); ma = r.material("Rope", (0.4, 0.3, 0.2))
    r.node("Stay", mesh=flat_grid(r, "Stay", ma, 7, 7, mask=lambda i, j: i < 2 or j < 2)); r.node("Pane", mesh=flat_grid(r, "Pane", ma, 2, 2), translation=[2.0, 0.0, 0.0])
    recipe(out, "fx_c_soup_L", r.write(models, "fx_c_soup_L"), [("Stay", 22, {}), ("Pane", 22, {})], shroudReducePct=50.0)
    # the RAILING tier (2026-11-12): role 24, its names in the railingreduce= tag; soup like the two above (a weld tier would leave the grid's faces)
    r = Rig(); ma = r.material("Steel", (0.5, 0.5, 0.5))
    r.node("Rail", mesh=flat_grid(r, "Rail", ma, 7, 7, mask=lambda i, j: i < 2 or j < 2)); r.node("Post", mesh=flat_grid(r, "Post", ma, 6, 6), translation=[3.0, 0.0, 0.0])
    r.node("Other", mesh=r.mesh("Other", at=(6.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_c_soup_railing", r.write(models, "fx_c_soup_railing"), [("Rail", 24, {}), ("Post", 24, {}), ("Other", 0, {})], railingReducePct=60.0)
    # the CHAIN tier (2026-11-25): role 26, its names in the chainreduce= tag (sent because parts are marked); soup like the three above
    r = Rig(); ma = r.material("Iron", (0.3, 0.3, 0.3))
    r.node("Cable", mesh=flat_grid(r, "Cable", ma, 7, 7, mask=lambda i, j: i < 2 or j < 2)); r.node("Link", mesh=flat_grid(r, "Link", ma, 6, 6), translation=[3.0, 0.0, 0.0])
    r.node("Other", mesh=r.mesh("Other", at=(6.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_c_soup_chain", r.write(models, "fx_c_soup_chain"), [("Cable", 26, {}), ("Link", 26, {}), ("Other", 0, {})], chainReducePct=70.0)
    r = Rig(); ma = r.material("Rope", (0.4, 0.3, 0.2))
    r.node("Shroud", mesh=flat_grid(r, "Shroud", ma, 61, 41, bump=0.02))
    recipe(out, "fx_c_soup_bumpy", r.write(models, "fx_c_soup_bumpy"), [("Shroud", 15, {})], riggingReducePct=80.0)
    # A collapse in the first BSP cell splices away an edge queued for a later one. The script dies in stage 2.
    r = Rig(); ma = r.material("Rope")
    r.node("Shroud", mesh=chunk_splice(r, ma)); r.node("Other", mesh=r.mesh("Other", at=(30, 0, 0), material=ma))
    recipe(out, "fx_d_chunk_splice", r.write(models, "fx_d_chunk_splice"), [("Shroud", 15, {}), ("Other", 0, {})], sub="recipes_exit", riggingReducePct=80.0)
    # Corner data through the soup's joins, vertex collapse and triangulation: custom normals, colours and two UV layers.
    r = Rig(); ma = r.material("Rope")
    mesh = flat_grid(r, "ColouredNet", ma, 6, 6)
    attrs = r.meshes[mesh]["primitives"][0]["attributes"]
    attrs["NORMAL"] = r.b.accessor([(0.2, -0.4, 0.8944272)] * 36, "f", "VEC3", minmax=False)
    attrs["COLOR_0"] = r.b.accessor([(i / 35.0, .5, .25, 1.0) for i in range(36)], "f", "VEC4", minmax=False)
    attrs["TEXCOORD_1"] = r.b.accessor([(i / 7.0, 1.0 - i / 35.0) for i in range(36)], "f", "VEC2", minmax=False)
    r.node("ColouredNet", mesh=mesh); r.node("Other", mesh=r.mesh("Other", at=(3, 0, 0), material=ma))
    recipe(out, "fx_c_soup_attributes", r.write(models, "fx_c_soup_attributes"), [("ColouredNet", 15, {}), ("Other", 0, {})], riggingReducePct=90.0)
    # Faces wound against each other: the dissolve's NORMAL delimiter (the unset flag slot's default), on the edges and the vertices.
    r = Rig(); ma = r.material("Rope")
    r.node("Patch", mesh=flat_grid(r, "Patch", ma, 7, 7, wound=lambda i, j, k: k == 1 and (i + 2 * j) % 3 == 0))
    r.node("Seam", mesh=flat_grid(r, "Seam", ma, 7, 7, wound=lambda i, j, k: j >= 3, nudge=lambda i, j: (0.003 if i % 2 else -0.003) if j == 3 else 0.0),
           translation=[2.0, 0.0, 0.0])
    r.node("Other", mesh=r.mesh("Other", at=(5, 0, 0), material=ma))
    recipe(out, "fx_c_soup_wound", r.write(models, "fx_c_soup_wound"), [("Patch", 15, {}), ("Seam", 15, {}), ("Other", 0, {})], riggingReducePct=90.0)
    # ---- stage 3 (step (d), part d1: the frame every rig shares)
    # fx_r_wheels: two tires thin along Y with an off-centre bolt joining the first (the 0.75 rule), a cube wheel (its extents tie:
    # the axle is the first, X), the tire listed twice; the wave rock on (RootHull carries the body); a rudder that is also listed as
    # preserve (the rudder key wins), a preserve and a flip part, a missing name in each of the three lists (the WARNs); a body part
    # named Mesh_Wheel_00 still in the scene when the first wheel group is renamed (Mesh_Wheel_00.001), joined away later; an
    # animated body part joined into the hull (its world at the current frame)
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("TireL", mesh=r.mesh("TireL", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 2.0, 0.0], scale=[1.0, 0.3, 1.0])
    r.node("BoltL", mesh=r.mesh("BoltL", at=(0.2, -0.05, 0.2), size=0.1, material=ma), translation=[0.0, 2.0, 0.0])
    r.node("TireR", mesh=r.mesh("TireR", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, -2.0, 0.0], scale=[1.0, 0.3, 1.0])
    r.node("BoltR", mesh=r.mesh("BoltR", at=(-0.3, -0.05, -0.3), size=0.1, material=ma), translation=[0.0, -2.0, 0.0])
    r.node("Disc", mesh=r.mesh("Disc", at=(-0.5, -0.5, -0.5), material=ma), translation=[8.0, 0.0, 0.0], scale=[0.8, 0.8, 0.1])
    r.node("RudWheel", mesh=r.mesh("RudWheel", at=(-0.2, -0.2, -0.2), size=0.4, material=ma), translation=[11.0, 0.0, 0.0])
    r.node("Cube", mesh=r.mesh("Cube", at=(-0.25, -0.25, -0.25), size=0.5, material=ma), translation=[5.0, 0.0, 0.0])
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, 0.0), size=2.0, material=ma))
    r.node("Mesh_Wheel_00", mesh=r.mesh("Taken", at=(1.5, 0.0, 0.0), size=0.3, material=ma))
    anim_node = r.node("Turn", mesh=r.mesh("Turn", at=(-1.5, 0.0, 0.0), size=0.3, material=ma, colors=True, uv2=True))
    a0 = r.anim("Bob"); r.key(a0, anim_node, "translation", [0.0, 1.0], [(0.0, 0.0, 0.5), (0.0, 0.0, 1.5)])
    r.node("Rud", mesh=r.mesh("Rud", at=(-3.0, 0.0, 0.0), size=0.4, material=ma))
    r.node("Keep", mesh=r.mesh("Keep", at=(-3.0, 1.0, 0.0), size=0.4, material=ma))
    r.node("Flp", mesh=r.mesh("Flp", at=(-3.0, -1.0, 0.0), size=0.4, material=ma))
    recipe(out, "fx_r_wheels", r.write(models, "fx_r_wheels"),
           [("TireL", 1, {}), ("BoltL", 1, {}), ("TireR", 1, {}), ("BoltR", 1, {}), ("TireL", 1, {}), ("Cube", 1, {}), ("Disc", 1, {}), ("RudWheel", 1, {}),
            ("RudWheel", 18, {}), ("Hull", 0, {}), ("Mesh_Wheel_00", 0, {}),
            ("Turn", 0, {}), ("Rud", 18, {}), ("Rud", 19, {}), ("Keep", 19, {}), ("Flp", 20, {}), ("GhostRudder", 18, {}), ("GhostKeep", 19, {}),
            ("GhostFlip", 20, {})],
           waveEnabled=True, rockDegrees=5.0, rockFrames=15, rockPitchDeg=2.4, preserveReducePct=30.0)
    # fx_r_axis: the axle forced to Z on a tire thin along Y; the wave on with a one-frame cycle (rock_frames 1 < 2: no RootHull)
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Tire", mesh=r.mesh("Tire", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 2.0, 0.0], scale=[1.0, 0.3, 1.0])
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, 0.0), size=2.0, material=ma))
    r.node("Keep", mesh=r.mesh("Keep", at=(4.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_r_axis", r.write(models, "fx_r_axis"), [("Tire", 1, {}), ("Hull", 0, {}), ("Keep", 19, {})], axisChoice=3, waveEnabled=True, rockDegrees=5.0, rockFrames=1)
    # fx_r_wheel_centre (2026-11-23, the H.L. Hunley's screw): wheelcentre=area. A three-bladed screw (its box centre 0.19 off the
    # shaft, its surface centroid on it), a fan of TWO parts - a hub and one blade beside it, the centroid taken over the whole
    # cluster -, and a main rotor, which keeps its hub. fx_r_wheel_centre_box is the same model without the tag (the box centres,
    # no line); _x forces the axle to X (the pivot keeps the box centre along X and takes the centroid across it); _flat is a wheel
    # of one zero-area triangle (the WARNING, the box centre kept).
    def screw_model(key):
        r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
        r.node("Screw", mesh=screw(r, "Screw", ma), translation=[0.0, 1.0, -3.0])
        r.node("FanHub", mesh=r.mesh("FanHub", at=(-0.5, -0.5, -0.5), material=ma), translation=[6.0, 1.0, 0.0], scale=[1.0, 1.0, 0.2])
        r.node("FanBlade", mesh=raw_mesh(r, "FanBlade", ma, [(0.1, 0.1, 0.0), (0.6, 0.2, 0.0), (0.3, 0.7, 0.05), (0.7, 0.6, 0.05)], [0, 1, 2, 1, 3, 2]), translation=[6.0, 1.0, 0.0])
        # the rotor: a flat triangular plate, whose surface centroid is NOT its box centre - a rotor moved by the tag would show
        r.node("Mast", mesh=raw_mesh(r, "Mast", ma, [(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 0.0, -1.0), (0.0, 0.2, 0.0), (1.0, 0.2, 0.0), (0.0, 0.2, -1.0)],
                                     [0, 1, 2, 3, 5, 4, 0, 3, 4, 0, 4, 1, 1, 4, 5, 1, 5, 2, 2, 5, 3, 2, 3, 0]), translation=[-6.0, 2.0, 0.0])
        r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, -1.0), size=2.0, material=ma))
        return r.write(models, key)
    # FanBlade is listed TWICE (review 2026-11-23): one surface, weighed once - weighed twice the fan's pivot moves
    screw_parts = [("Screw", 1, {}), ("FanHub", 1, {}), ("FanBlade", 1, {}), ("FanBlade", 1, {}), ("Mast", 8, {}), ("Hull", 0, {})]
    recipe(out, "fx_r_wheel_centre", screw_model("fx_r_wheel_centre"), screw_parts, wheelCentre=1)
    recipe(out, "fx_r_wheel_centre_box", screw_model("fx_r_wheel_centre_box"), screw_parts)
    recipe(out, "fx_r_wheel_centre_x", screw_model("fx_r_wheel_centre_x"), screw_parts, wheelCentre=1, axisChoice=1)
    recipe(out, "fx_r_wheel_centre_z", screw_model("fx_r_wheel_centre_z"), screw_parts, wheelCentre=1, axisChoice=3)
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Line", mesh=raw_mesh(r, "Line", ma, [(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (2.0, 0.0, 0.0)], [0, 1, 2]), translation=[4.0, 0.0, 0.0])
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, -1.0), size=2.0, material=ma))
    recipe(out, "fx_r_wheel_centre_flat", r.write(models, "fx_r_wheel_centre_flat"), [("Line", 1, {}), ("Hull", 0, {})], wheelCentre=1)
    # fx_r_wheel_group (2026-12-14, a battering ram whose front wheels orbited its rear axle): wheelgroup=part. Two axles, each ONE
    # part with both its wheels: 1.8 (the rear 1.81, so it sorts first) long across the vehicle, 0.52 thick, their centres 1.0
    # apart - inside 0.75 of the rear's largest extent, so by distance both go to one hub. Under the tag each is its own wheel.
    # The rear axle is listed TWICE (one part, one wheel); a tire far off has a bolt in its reach, which the tag sets apart
    # as a wheel of its own (the trade the setting names). _off is the same model without the tag; _auto leaves the axle on AUTO.
    def axle_model(key, front=1.8):
        r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
        r.node("Rear", mesh=r.mesh("Rear", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 0.26, 0.5], scale=[1.81, 0.52, 0.52])
        r.node("Front", mesh=r.mesh("Front", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 0.26, -0.5], scale=[front, 0.52, 0.52])
        r.node("Tire", mesh=r.mesh("Tire", at=(-0.5, -0.5, -0.5), material=ma), translation=[6.0, 0.5, 0.0], scale=[0.2, 1.0, 1.0])
        r.node("Bolt", mesh=r.mesh("Bolt", at=(-0.5, -0.5, -0.5), material=ma), translation=[6.15, 0.8, 0.0], scale=[0.1, 0.1, 0.1])
        r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 1.0, 0.0], scale=[1.2, 0.8, 2.0])
        return r.write(models, key)
    axle_parts = [("Rear", 1, {}), ("Front", 1, {}), ("Rear", 1, {}), ("Tire", 1, {}), ("Bolt", 1, {}), ("Hull", 0, {})]
    # Include the probe boxes in Blender axes for the window's Verify check.
    def probe_box(center, size):
        return {"center": dict(zip("xyz", center)), "size": dict(zip("xyz", size))}
    probe_boxes = {
        "Rear": probe_box((0.0, -0.5, 0.26), (1.81, 0.52, 0.52)),
        "Front": probe_box((0.0, 0.5, 0.26), (1.8, 0.52, 0.52)),
        "Tire": probe_box((6.0, 0.0, 0.5), (0.2, 1.0, 1.0)),
        "Bolt": probe_box((6.15, 0.0, 0.8), (0.1, 0.1, 0.1)),
    }
    probed_axle_parts = [(name, role, probe_boxes.get(name, extra)) for name, role, extra in axle_parts]
    recipe(out, "fx_r_wheel_group", axle_model("fx_r_wheel_group"), probed_axle_parts, wheelGroup=1, axisChoice=1)
    recipe(out, "fx_r_wheel_group_off", axle_model("fx_r_wheel_group_off"), probed_axle_parts, axisChoice=1)
    recipe(out, "fx_r_wheel_group_auto", axle_model("fx_r_wheel_group_auto"), axle_parts, wheelGroup=1)
    # _len: the front axle 1.2 long. Under the tag with the axle forced a wheel's diameter is read ACROSS the axle: both axles 0.52.
    recipe(out, "fx_r_wheel_group_len", axle_model("fx_r_wheel_group_len", front=1.2), axle_parts, wheelGroup=1, axisChoice=1)
    # _z: the axle forced to Z (glTF's Y, up). A post 2.0 tall and 0.3 across and a disc 0.4 tall and 0.5 across: by the largest
    # extent the post sorts first; across Z the disc is the larger wheel.
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Post", mesh=r.mesh("Post", at=(-0.5, -0.5, -0.5), material=ma), translation=[-3.0, 1.0, 0.0], scale=[0.3, 2.0, 0.3])
    r.node("Disc", mesh=r.mesh("Disc", at=(-0.5, -0.5, -0.5), material=ma), translation=[3.0, 0.2, 0.0], scale=[0.5, 0.4, 0.5])
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 1.0, 0.0], scale=[1.2, 0.8, 2.0])
    recipe(out, "fx_r_wheel_group_z", r.write(models, "fx_r_wheel_group_z"), [("Post", 1, {}), ("Disc", 1, {}), ("Hull", 0, {})], wheelGroup=1, axisChoice=3)
    # _centre: the tag beside wheelcentre=area, the bolt a Secondary wheel (29)
    recipe(out, "fx_r_wheel_group_centre", axle_model("fx_r_wheel_group_centre"),
           [("Rear", 1, {}), ("Front", 1, {}), ("Tire", 1, {}), ("Bolt", 29, {}), ("Hull", 0, {})], wheelGroup=1, wheelCentre=1, axisChoice=1)
    # fx_r_many: 101 wheels far apart - 101 clusters, the last bone Wheel_100 (the %02d field widens); the first only 0.1 wide (its bone
    # takes the 0.05 floor; sorted last, it is Wheel_100); the other 100 tie on size (the stable sort keeps their list order)
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    for i in range(101):
        r.node("W%03d" % i, mesh=r.mesh("W%03d" % i, at=(3.0 * i, 0.0, 0.0), size=0.1 if i == 0 else 0.5, material=ma))
    r.node("Hull", mesh=r.mesh("Hull", at=(0.0, 3.0, 0.0), size=2.0, material=ma))
    recipe(out, "fx_r_many", r.write(models, "fx_r_many"), [("W%03d" % i, 1, {}) for i in range(101)] + [("Hull", 0, {})])
    # fx_r_wall (2026-10-31): 130 clusters + Root = 131 bones, past the 126-bone budget - the finished rig says so (*** WARNING)
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    for i in range(130):
        r.node("W%03d" % i, mesh=r.mesh("W%03d" % i, at=(3.0 * i, 0.0, 0.0), size=0.5, material=ma))
    r.node("Hull", mesh=r.mesh("Hull", at=(0.0, 3.0, 0.0), size=2.0, material=ma))
    recipe(out, "fx_r_wall", r.write(models, "fx_r_wall"), [("W%03d" % i, 1, {}) for i in range(130)] + [("Hull", 0, {})])
    # fx_r_missing_wheel: a wheel name the scene has not - find()'s VEHICLE ERROR and exit in stage 3
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull\u00a0Gap\u200bX", mesh=r.mesh("Hull\u00a0Gap\u200bX", material=ma)); r.node("Tire", mesh=r.mesh("Tire", at=(3.0, 0.0, 0.0), material=ma))
    r.node("Bob's", mesh=r.mesh("Bobs", at=(6.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_r_missing_wheel", r.write(models, "fx_r_missing_wheel"), [("Hull\u00a0Gap\u200bX", 0, {}), ("Tire", 1, {}), ("Bob's", 0, {}), ("Ghost's wheel", 1, {})], sub="recipes_exit")
    # fx_r_slotless: meshes without material slots joined - a wheel cluster whose active has none (the empty slot first), a hull
    # whose second member has none (the empty slot after Paint), a second cluster of two slot-less parts (the set dropped again)
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("WheelBare", mesh=r.mesh("WheelBare", at=(-0.5, -0.5, -0.5)), translation=[0.0, 2.0, 0.0], scale=[1.0, 0.3, 1.0])
    r.node("WheelHub", mesh=r.mesh("WheelHub", at=(-0.2, -0.1, -0.2), size=0.4, material=ma), translation=[0.0, 2.0, 0.0])
    r.node("BareA", mesh=r.mesh("BareA", at=(-0.5, -0.5, -0.5)), translation=[0.0, -2.0, 0.0], scale=[1.0, 0.3, 1.0])
    r.node("BareB", mesh=r.mesh("BareB", at=(-0.2, -0.1, -0.2), size=0.4), translation=[0.0, -2.0, 0.0])
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, 0.0), size=2.0, material=ma)); r.node("Bare", mesh=r.mesh("Bare", at=(3.0, 0.0, 0.0)))
    recipe(out, "fx_r_slotless", r.write(models, "fx_r_slotless"), [("WheelBare", 1, {}), ("WheelHub", 1, {}), ("BareA", 1, {}), ("BareB", 1, {}), ("Hull", 0, {}), ("Bare", 0, {})])
    # fx_r_stale: the WHEEL tier is the last active one and decimates nothing (8 vertices after the weld), so no evaluation follows
    # its to_mesh: the wheel's bound_box still holds the merged twin, and its bone sits at the stale centre
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Tire", mesh=box_with_double(r, "Tire", ma), translation=[0.0, 2.0, 0.0]); r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, 0.0), size=2.0, material=ma))
    recipe(out, "fx_r_stale", r.write(models, "fx_r_stale"), [("Tire", 1, {}), ("Hull", 0, {})], wheelReducePct=50.0)
    # fx_r_turret_reduce (2026-10-16): the TURRET tier - a seamed 11x11 heightfield marked Turret at 60 %: the weld closes the seam,
    # the collapse runs, and the Turret bone is measured from the reduced mesh
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, 0.0), size=2.0, material=ma)); r.node("Cupola", mesh=grid_seam(r, "Cupola", ma, 11), translation=[0.0, 0.0, 2.0])
    recipe(out, "fx_r_turret_reduce", r.write(models, "fx_r_turret_reduce"), [("Hull", 0, {}), ("Cupola", 2, {})], turretReducePct=60.0)
    # The turret tier between Wheel and Gun, clamped at 95; its two materials keep their seam split during the weld.
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7)); mb = r.material("Trim", (0.8, 0.6, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(0, -3, 0), material=ma))
    r.node("Cupola", mesh=box_split(r, "Cupola", (ma, mb)))
    r.node("Wheel", mesh=box_split(r, "Wheel", (ma, ma)), translation=[3, 0, 0])
    r.node("Barrel", mesh=grid_seam(r, "Barrel", ma, 5), translation=[0, 3, 0])
    recipe(out, "fx_r_turret_tiers", r.write(models, "fx_r_turret_tiers"), [("Hull", 0, {}), ("Cupola", 2, {}), ("Wheel", 1, {}), ("Barrel", 7, {})],
           wheelReducePct=40.0, turretReducePct=120.0, gunReducePct=30.0)
    # Exactly 0.5 skips the whole tier, including the weld: the seamed turret must stay at 24 vertices.
    r = Rig(); ma = r.material("Paint", (0.3, 0.5, 0.7))
    r.node("Hull", mesh=r.mesh("Hull", at=(0, -3, 0), material=ma)); r.node("Cupola", mesh=box_split(r, "Cupola", (ma, ma)))
    recipe(out, "fx_r_turret_threshold", r.write(models, "fx_r_turret_threshold"), [("Hull", 0, {}), ("Cupola", 2, {})], turretReducePct=0.5)
    # fx_r_orphan: a node in no scene, created FIRST (the Orphan Nodes collection: listed after the scene's own objects), kept as a
    # rudder so it survives the join: VehicleRig links between the two
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    stray = r.node("Stray", mesh=r.mesh("Stray", at=(4.0, 0.0, 0.0), material=ma)); r.roots.remove(stray)
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, 0.0), size=2.0, material=ma)); r.node("Tire", mesh=r.mesh("Tire", at=(-0.5, 2.0, -0.5), material=ma))
    recipe(out, "fx_r_orphan", r.write(models, "fx_r_orphan"), [("Hull", 0, {}), ("Tire", 1, {}), ("Stray", 18, {})], sub="recipes_exit")
    # fx_r_noscene: the one scene lists no node - every object in Orphan Nodes, VehicleRig first in scene.objects
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, 0.0), size=2.0, material=ma)); r.node("Tire", mesh=r.mesh("Tire", at=(-0.5, 2.0, -0.5), material=ma)); r.roots.clear()
    recipe(out, "fx_r_noscene", r.write(models, "fx_r_noscene"), [("Hull", 0, {}), ("Tire", 1, {})], sub="recipes_exit")
    # the sail-fold and oar dials Python reads unconditionally (argv 72, 73, 75, 56-59): a bad one kills the script before the dials
    for key in ("fx_d_sailfold_frames", "fx_d_sailfold_inf", "fx_d_oar_lift", "fx_d_sailfold_overflow", "fx_d_unicode_fold"):
        r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
        r.node("Hull", mesh=r.mesh("Hull", material=ma)); r.node("Tire", mesh=r.mesh("Tire", at=(3.0, 0.0, 0.0), material=ma))
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Tire", 1, {})], sub="recipes_exit")
    # fx_r_noscene1: one mesh node in no scene - the source's single object, so the loose split (unguarded) selects it first
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=r.mesh("Hull", material=ma)); r.roots.clear()
    recipe(out, "fx_r_noscene1", r.write(models, "fx_r_noscene1"), [("Hull", 0, {})], sub="recipes_exit")
    # ---- stage 3, part d2 (the sail, rigging on the sail, the flag)
    # fx_r_sail (glTF is Y-up: Blender's z is the glTF y): a standing canvas (a 5 x 9 grid in the glTF XY plane, 4 tall) under the sail
    # fold - its rows fall in all four height bands, the sail's rise and the fold drop take their quarter-height branches; a topsail
    # above it also marked as a wheel (the Sail bone wins); a jib that is also a rudder (banded, keyed apart); a burgee that is sail and
    # flag (the Flag bone, banded inside Mesh_Flag); rigging riding the sail (its own mesh), a halyard that is rigging and flag, and a
    # rigging name the scene has not (skipped silently); a missing sail name (the WARN); an animated sail part (its world off the
    # identity in the bands and the box); a struck flag (the 0.3 rise floor); a wheel
    # fx_r_sail_single / fx_r_sail_rudder_single (2026-12-18): the same model with the Sail row's, then the Rudder row's 2-sided box
    # unticked (saildouble=off / rudderdouble=off). The jib is listed as sail AND rudder: a rudder's own mesh, which under the fold
    # carries the groups of the bands it hangs in (here SailF2 and SailF3; the lowest band is the one named "Sail"), so its doubling
    # is the RUDDER's: doubled with the Sail box unticked, left with the Rudder box unticked. The burgee (sail and flag) is in the Flag mesh, which has no box; the
    # rigging on the Sail bone was never doubled with the canvas
    for key, single in (("fx_r_sail", {}), ("fx_r_sail_single", {"sailSingleSided": True}), ("fx_r_sail_rudder_single", {"rudderSingleSided": True})):
        r = Rig(); ma = r.material("Canvas", (0.9, 0.9, 0.8))
        r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, 0.0), size=2.0, material=ma))
        r.node("Canvas", mesh=flat_grid(r, "Canvas", ma, 5, 9), translation=[-1.0, 0.0, 2.0], scale=[2.0, 4.0, 1.0])
        r.node("Topsail", mesh=r.mesh("Topsail", at=(-0.2, 4.2, 1.8), size=0.4, material=ma))
        r.node("Jib", mesh=r.mesh("Jib", at=(1.2, 1.0, 1.8), size=0.6, material=ma))
        r.node("Burgee", mesh=r.mesh("Burgee", at=(-1.6, 2.5, 1.8), size=0.3, material=ma))
        streamer = r.node("Streamer", mesh=r.mesh("Streamer", at=(0.8, 3.0, 1.8), size=0.3, material=ma))
        a1 = r.anim("Flutter"); r.key(a1, streamer, "translation", [0.0, 1.0], [(0.0, 0.5, 0.0), (0.0, 0.9, 0.0)])
        r.node("Rope", mesh=r.mesh("Rope", at=(1.5, 0.0, 1.0), size=0.2, material=ma))
        r.node("Halyard", mesh=r.mesh("Halyard", at=(1.9, 0.5, 1.0), size=0.2, material=ma))
        r.node("Pennant", mesh=r.mesh("Pennant", at=(-3.0, 0.0, 3.0), size=0.5, material=ma))
        r.node("Wheel", mesh=r.mesh("Wheel", at=(-0.5, -1.5, -0.5), material=ma), scale=[1.0, 0.3, 1.0])
        recipe(out, key, r.write(models, key),
               [("Hull", 0, {}), ("Canvas", 14, {}), ("Topsail", 14, {}), ("Topsail", 1, {}), ("Jib", 14, {}), ("Jib", 18, {}), ("Burgee", 14, {}),
                ("Burgee", 17, {}), ("Streamer", 14, {}), ("GhostSail", 14, {}), ("Rope", 15, {}), ("Halyard", 15, {}), ("Halyard", 17, {}),
                ("GhostRope", 15, {}), ("Pennant", 17, {}), ("Wheel", 1, {})], sailFoldIdle=True, **single)
    # fx_r_flagfold: the flag hinged at its top under flagfold= (-30 degrees over 8 frames); a missing flag name (the WARN); rigging with
    # no sail stays on the body
    r = Rig(); ma = r.material("Cloth", (0.8, 0.2, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, 0.0), size=2.0, material=ma))
    r.node("Tripod", mesh=r.mesh("Tripod", at=(0.5, -0.25, 2.0), size=0.5, material=ma), scale=[1.0, 6.0, 1.0])   # 3 tall: the quarter-height rise
    r.node("Rope", mesh=r.mesh("Rope", at=(1.5, 0.0, 1.0), size=0.2, material=ma))
    recipe(out, "fx_r_flagfold", r.write(models, "fx_r_flagfold"), [("Hull", 0, {}), ("Tripod", 17, {}), ("GhostFlag", 17, {}), ("Rope", 15, {})],
           flagFoldOn=True, flagFoldDeg=-30.0, flagFoldFrames=8)
    # A decimal just above the halfway rounding boundary above 0.5: Python keeps it > 0.5, so the weld runs (24 -> 8
    # vertices), while Framework's double.Parse rounded it to 0.5 and skipped the entire tier.
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=box_split(r, "Hull", (ma, ma))); r.node("Other", mesh=r.mesh("Other", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_r_numeric_pct", r.write(models, "fx_r_numeric_pct"), [("Hull", 0, {}), ("Other", 16, {})], sub="recipes_exit")
    # A sail with exactly zero world height (glTF XZ -> Blender XY): the 1e-6 fold-height clamp; every rigging name
    # missing; an enabled flagfold whose blank fields take the script's defaults. These are valid argument variants.
    r = Rig(); ma = r.material("Cloth", (0.8, 0.2, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", material=ma))
    p = r.b.accessor([(-1, 0, 0), (1, 0, 0), (1, 0, 1), (-1, 0, 1)], "f", "VEC3")
    idx = r.b.accessor([0, 1, 2, 0, 2, 3], "H", "SCALAR", minmax=False)
    mesh = len(r.meshes); r.meshes.append({"name": "Sheet", "primitives": [{"attributes": {"POSITION": p}, "indices": idx, "material": ma}]})
    r.node("Sheet", mesh=mesh); r.node("Flag", mesh=r.mesh("Flag", at=(3.0, 0.0, 0.0), material=ma))
    recipe(out, "fx_r_flat_sail", r.write(models, "fx_r_flat_sail"), [("Hull", 0, {}), ("Sheet", 14, {}), ("GhostRope", 15, {}), ("Flag", 17, {})],
           sailFoldIdle=True, flagFoldOn=True, sub="recipes_exit")
    # ---- stage 3, part d3 (the turret, the gun assembly, the trails); glTF is Y-up: Blender's z is the glTF y, its y the glTF -z
    # fx_r_turret: two turret parts (one Turret bone at their combined box), a tube along x on the turret with a wide muzzle brake at its
    # far end (the brake pins the tip) and recoil at 0.2 (RecoilArm + Barrel; the brake rides the Barrel), the pivot at 0.3; a trail arm
    # (a bone hinged at its end nearer the body), a trail of three vertices and one whose four vertices coincide (no bone for either)
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, -1.0), size=2.0, material=ma))
    r.node("Dome", mesh=r.mesh("Dome", at=(-0.5, 1.0, -0.5), size=1.0, material=ma)); r.node("Ring", mesh=r.mesh("Ring", at=(-0.1, 1.0, -0.1), size=0.2, material=ma), scale=[7.0, 1.0, 7.0])   # x, z -0.7 .. 0.7 round the dome
    r.node("Tube", mesh=r.mesh("Tube", at=(0.5 / 15.0, 1.4, -0.1), size=0.2, material=ma), scale=[15.0, 1.0, 1.0])   # x 0.5 .. 3.5 (the node scale scales the offset too)
    r.node("Brake", mesh=r.mesh("Brake", at=(3.5, 1.3, -0.2), size=0.4, material=ma))
    r.node("Arm", mesh=r.mesh("Arm", at=(-1.0, -0.8, 0.2), size=0.2, material=ma), scale=[1.0, 1.0, 20.0])
    r.node("Stub", mesh=raw_mesh(r, "Stub", ma, [(-1.5, -0.8, 0.5), (-1.4, -0.8, 0.5), (-1.5, -0.7, 0.5)], [0, 1, 2]))
    r.node("Pin", mesh=raw_mesh(r, "Pin", ma, [(-1.8, -0.5, 0.5)] * 4, [0, 1, 2, 0, 2, 3]))
    r.node("Mantlet", mesh=r.mesh("Mantlet", at=(0.3, 1.3, -0.3), size=0.6, material=ma))
    recipe(out, "fx_r_turret", r.write(models, "fx_r_turret"),
           [("Hull", 0, {}), ("Dome", 2, {}), ("Ring", 2, {}), ("Ring", 1, {}), ("Tube", 7, {}), ("Brake", 11, {}), ("Brake", 7, {}), ("Mantlet", 7, {}),
            ("Mantlet", 12, {}), ("Stub", 10, {}), ("Arm", 10, {}), ("Pin", 10, {})],
           gunPivot=0.3, recoilDist=0.2, waveEnabled=True, rockDegrees=4.0, rockFrames=15)
    # fx_r_cradle_only: only a cradle marked (the span from the cradle: no tube), recoil on (no tube: no split); a gun with no turret
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, -1.0), size=2.0, material=ma))
    r.node("Cradle", mesh=r.mesh("Cradle", at=(0.5, 1.0, -0.2), size=0.4, material=ma), scale=[5.0, 1.0, 1.0])
    recipe(out, "fx_r_cradle_only", r.write(models, "fx_r_cradle_only"), [("Hull", 0, {}), ("Cradle", 12, {})], recoilDist=0.5)
    # fx_r_vertical: a tube standing upright (its bore along z: the recoil arc's axis takes the fallback cross with y)
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, -1.0), size=2.0, material=ma))
    r.node("Mortar", mesh=r.mesh("Mortar", at=(-0.1, 1.0, -0.1), size=0.2, material=ma), scale=[1.0, 15.0, 1.0])
    recipe(out, "fx_r_vertical", r.write(models, "fx_r_vertical"), [("Hull", 0, {}), ("Mortar", 7, {})], recoilDist=0.3, gunPivot=0.0)
    # fx_r_spike: a muzzle brake and no gun (the tube is the brake), a three-vertex one - fewer than 4 tube points: the head stays at the
    # box centre, nothing printed, recoil on its defaults ((0, -1, 0), a slide of 1)
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, -1.0), size=2.0, material=ma))
    r.node("Spike", mesh=raw_mesh(r, "Spike", ma, [(1.0, 1.2, 0.0), (2.0, 1.2, 0.0), (1.0, 1.4, 0.0)], [0, 1, 2]))
    recipe(out, "fx_r_spike", r.write(models, "fx_r_spike"), [("Hull", 0, {}), ("Spike", 11, {})], recoilDist=0.4)
    # fx_r_gunpoint: a tube of four coincident vertices (a zero span: no GUNSPAN line; under recoil the stage 3 warning and no arm -
    # until 2026-11-07 stage 4 died dividing by the zero radius)
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, -1.0), size=2.0, material=ma))
    r.node("Dot", mesh=raw_mesh(r, "Dot", ma, [(1.5, 1.2, 0.0)] * 4, [0, 1, 2, 0, 2, 3]))
    recipe(out, "fx_r_gunpoint", r.write(models, "fx_r_gunpoint"), [("Hull", 0, {}), ("Dot", 7, {})], recoilDist=0.4)
    # fx_r_pivot_end: the pivot at the muzzle (1.0) under recoil - the bore from the breech->muzzle span (until 2026-11-07 from
    # gc ~ muzzle, a float32 residue: +Y here, zero on the Wespe's coordinates)
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", at=(-2.0, -1.0, -1.0), size=2.0, material=ma))
    r.node("Tube", mesh=r.mesh("Tube", at=(0.5 / 15.0, 1.4, -0.1), size=0.2, material=ma), scale=[15.0, 1.0, 1.0])
    recipe(out, "fx_r_pivot_end", r.write(models, "fx_r_pivot_end"), [("Hull", 0, {}), ("Tube", 7, {})], recoilDist=0.3, gunPivot=1.0)
    # A muzzle pivot also collapsed Deploy's lift vector, reversing +45/-45 on this +Y bore. Keep both directions
    # in the Blender parity corpus; the unit cases independently require sin(elevation) and the derived clearances.
    for key, elevation in (("fx_r_pivot_end_raise", 45.0), ("fx_r_pivot_end_lower", -45.0)):
        r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
        r.node("Hull", mesh=r.mesh("Hull", material=ma), scale=[2.0, 2.0, 2.0])
        r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[0.0, 0.0, -3.0], scale=[0.2, 0.2, 4.0])
        r.node("Trail", mesh=r.mesh("Trail", material=ma), translation=[0.0, 0.0, 3.0], scale=[0.2, 0.2, 4.0])
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Tube", 7, {}), ("Trail", 10, {})],
               recoilDist=0.25, gunPivot=1.0, gunDeployElev=elevation, trailSpreadDeg=30.0, trailFrames=10)
    # fx_r_recoil_buried: the breech clearance's WARNING branch - the trunnion at the breech (pivot 0), 45 degrees of deploy lift and a
    # 0.75 stroke on a 4-unit tube (Blender y 1..5 at z -0.1..0.1 over a hull floor at z -1): the trunnion is the breech VERTEX, the
    # corner (-0.1, 1, -0.1); slid back 3 units and raised, that corner lands 3 sin45 lower, at z -2.22, 1.22 below the floor. The
    # trail is what opens the Deploy clip.
    r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
    r.node("Hull", mesh=r.mesh("Hull", material=ma), scale=[2.0, 2.0, 2.0])
    r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[0.0, 0.0, -3.0], scale=[0.2, 0.2, 4.0])
    r.node("Trail", mesh=r.mesh("Trail", material=ma), translation=[0.0, 0.0, 3.0], scale=[0.2, 0.2, 4.0])
    recipe(out, "fx_r_recoil_buried", r.write(models, "fx_r_recoil_buried"), [("Hull", 0, {}), ("Tube", 7, {}), ("Trail", 10, {})],
           recoilDist=0.75, gunPivot=0.0, gunDeployElev=45.0, trailSpreadDeg=30.0, trailFrames=10)
    # fx_r_tracks_fallback / fx_r_tracks_recoil: LIVE tracks (tracksStatic off) - the tread pipeline the C# leaves by name (d6). The
    # 8-vertex belt gives no link pitch (fewer than 24 bottom-run vertices), so the skinning takes the carrier-blend fallback whose
    # groups came from a set in hash order; the recoil variant hangs a 1.4-unit tube (brake included) 8 units below the tracks: the
    # arc's pivot is R = 0.28 / tan(3 deg) = 5.3 above the bore, the tracks' centre 7.7 above it, so a sign test reading the track
    # centre (the old script's rebound _tc) swings the muzzle the other way. A brake pins the muzzle.
    def tracked(key, gun=False, sheet=False, inverted=False, wide=False, **more):
        r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
        r.node("Hull", mesh=r.mesh("Hull", at=(-1.5, 0.0, -1.0), size=2.0, material=ma), scale=[1.5, 1.0, 1.0])
        for i, (x, z) in enumerate(((1.6, 1.2), (-1.6, 1.2), (1.6, -1.2), (-1.6, -1.2))):
            r.node("W%d" % i, mesh=r.mesh("W%d" % i, at=(-0.5, -0.5, -0.5), material=ma), translation=[x, 0.0, z], scale=[0.8 if i < 2 else 0.6, 0.8 if i < 2 else 0.6, 0.25])
        if inverted:
            # the same belt wound INSIDE-OUT (every triangle facing its own inside): the inside-out fix reverses the island
            pos = [(x, y, z) for x in (-2.0, 2.0) for y in (-0.35, -0.25) for z in (1.15, 1.35)]
            idx = [0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3]
            idx = [i for t in range(0, len(idx), 3) for i in (idx[t], idx[t + 2], idx[t + 1])]
            r.node("Belt", mesh=raw_mesh(r, "Belt", ma, pos, idx))
        else:
            r.node("Belt", mesh=r.mesh("Belt", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, -0.3, 1.25], scale=[4.0, 0.1, 5.0 if wide else 0.2])
        parts = [("Hull", 0, {})] + [("W%d" % i, 1, {}) for i in range(4)] + [("Belt", 6, {})]
        fields = {}
        if gun:
            r.node("Tube", mesh=r.mesh("Tube", at=(0.5 / 5.0, -8.0, -0.1), size=0.2, material=ma), scale=[5.0, 1.0, 1.0])   # x 0.5 .. 1.5, 8 below
            r.node("Brake", mesh=r.mesh("Brake", at=(1.5, -8.1, -0.2), size=0.4, material=ma))
            parts += [("Tube", 7, {}), ("Brake", 11, {})]
            fields = dict(gunPivot=0.3, recoilDist=0.2, recoilFrames=16, recoilLead=0)
        if sheet:
            # a free-standing sheet above the hull, marked Two-sided (role 25): its back shows, the tread beside it is part of the model it is measured against
            pos = [(-0.4, 2.0, -0.3), (0.4, 2.0, -0.3), (0.4, 2.6, -0.3), (-0.4, 2.6, -0.3)]
            r.node("Sheet", mesh=raw_mesh(r, "Sheet", ma, pos, [0, 1, 2, 0, 2, 3])); parts.append(("Sheet", 25, {}))
        fields.update(more)
        recipe(out, key, r.write(models, key), parts, **fields)
    tracked("fx_r_tracks_fallback"); tracked("fx_r_tracks_recoil", gun=True)
    # A MOVING TREAD RUNS ALONG X (2026-12-26, the Sd.Kfz. 251/22: its hull imports along Y). The same rig turned onto Y by the
    # Orientation dial is the script's own refusal, by name (_tread_runs_along_y); a belt wider than long whose wheels are spread
    # along X is not one.
    tracked("fx_d_tracks_along_y", sub="recipes_exit", modelRot={"x": 0.0, "y": 0.0, "z": 90.0})
    tracked("fx_r_tracks_wide", wide=True)
    # the Caterpillar dial under Rigid links on a belt WITHOUT a link pitch (2026-12-24): the tread is not rebuilt from one link, it
    # keeps its band on the carriers - the script says the dial is not applied, and the GLB is the one without the dial
    tracked("fx_links_cat_nopitch", treadMode=1, caterpillarReducePct=50.0)
    # Links per track on that belt (2026-12-25): no link pitch, and the count cuts it into 12 links all the same - where
    # fx_r_tracks_fallback's Rigid-links twin above keeps the carriers and says which setting would cut it
    tracked("fx_links_count_nopitch", treadMode=1, treadCellsPerLink=1.0, treadLinkCount=12)
    # the finishing passes on a tread mesh of POLYGONS (2026-11-16): the whole-model doubling, the inside-out fix, a Two-sided part beside it
    tracked("fx_r_tracks_double", doubleSided=True); tracked("fx_r_tracks_insideout", fixInsideOut=True); tracked("fx_r_tracks_twosided", sheet=True)
    tracked("fx_r_tracks_inverted", inverted=True, fixInsideOut=True)
    tracked_roads(out, models)
    tracked_roads(out, models, key="fx_r_tracks_roads_double", doubleSided=True, fixInsideOut=True)
    # the wheel centre on a TRACKED vehicle (2026-11-23): the tread's wrap bones copy the sprocket's, the idler's and the road
    # wheels' bones, which no longer sit at the clusters' box centres - every reader of a wheel bone against a cluster centre shows
    tracked_roads(out, models, key="fx_r_tracks_centre", lugs=True, wheelCentre=1)
    tracked_roads(out, models, key="fx_r_tracks_wheel_group", lugs=True, tail=True, wheelGroup=1, axisChoice=2)
    # the Secondary wheel role (2026-12-06, the Mk I heavy tank's tail wheels, a half-track's front wheels): marked wheels beside the
    # track spin as wheels and are never its sprocket, idler, road or return wheels
    tracked_roads(out, models, key="fx_r_tracks_tail", tail=True)
    tracked_roads(out, models, key="fx_r_tracks_tail_static", tail=True, tracksStatic=True)   # the static tracks' wrap carriers skip them too
    rigid_tread_fixtures(out, models)
    two_sided_fixtures(out, models)
    # Stage 4 e3: Deploy direction/elevation and Recoil timing/stance; no frame_set in either action.
    for key, yaw, elev, spread, recoil, lead, recframes, wheel, gun in (
        ("fx_e3_deploy", 0, 32, 35, .25, 5, 10, True, True),
        ("fx_e3_deploy_only", 90, -24, 42, 0, 0, 16, False, True),
        ("fx_e3_offaxis", 27, 18, 35, .2, 0, 16, False, True),
        ("fx_e3_no_spread", 0, 45, .01, .25, 3, 30, True, True),
        ("fx_e3_negative", 0, 30, -35, .25, 0, 3, False, True),
        ("fx_e3_no_gun", 180, 45, 35, .25, 0, 16, False, False),
        ("fx_e3_long_lead", 270, 45, 35, .3, 24, 30, True, True),
        ("fx_e3_vertical", 0, 25, 35, .3, 0, 10, False, True),
        ("fx_e3_action_names", 0, 32, 35, .25, 5, 10, False, True),
    ):
        r = Rig(); ma = r.material("Steel", (.4, .4, .45))
        r.node("Hull", mesh=r.mesh("Hull", material=ma), translation=[0, .5, 0], scale=[2, 1, 2])
        r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[0, 1.5, -2], scale=[.25, 4, .25] if key == "fx_e3_vertical" else [.25, .25, 4])
        for x, name in ((-.7, "Left"), (.7, "Right")):
            r.node(name, mesh=r.mesh(name, material=ma), translation=[x, .3, 2], scale=[.2, .2, 4])
        parts = [("Hull", 0, {}), ("Left", 10, {}), ("Right", 10, {})]
        if gun: parts.append(("Tube", 7, {}))
        if wheel:
            r.node("Wheel", mesh=r.mesh("Wheel", material=ma), translation=[1.2, .4, 0], scale=[.2, .8, .8]); parts.append(("Wheel", 1, {}))
        if key == "fx_e3_action_names":
            mast = r.node("Mast", mesh=r.mesh("Mast", size=.1, material=ma)); parts.append(("Mast", 19, {}))
            for name in ("Deploy", "Recoil", "Spin"):
                ak = r.anim(name); r.key(ak, mast, "translation", [0, 2], [(0, 0, 0), (.3, 0, 0)])
        recipe(out, key, r.write(models, key), parts, modelRot={"x": 0, "y": 0, "z": yaw}, gunDeployElev=elev, trailSpreadDeg=spread,
               recoilDist=recoil, recoilLead=lead, recoilFrames=recframes, trailFrames=13, waveEnabled=wheel, rockFrames=15, rockDegrees=3.0)
    # ---- the ROLL-BACK (rollback=<permille>|<frames>, 2026-12-28): the whole carriage rolls back and forward again in the Recoil
    # clip, on the RootRoll arm and the RootRollBody bone. glTF is Y-up: Blender's z is the glTF y, its y the glTF -z. The tube
    # runs along glTF -z (Blender +y, 1 .. 5), so the carriage rolls towards Blender -y; the wheels' axle is x, 0.8 across.
    for key, recoil, lead, recframes, roll, rollframes, wheels, tube, trails, more in (
        # the barrel's recoil AND the roll, two wheels on the ground, a lead-in, the roll longer than the recoil
        ("fx_roll_gun", .25, 3, 10, .8, 20, "ground", "tube", False, {}),
        # the roll SHORTER than the barrel's recoil (the clip keeps the recoil's length), one wheel, beside the wave rock (its
        # RootHull above the arm, unkeyed: the rock is keyed on the body bone, which is RootRollBody here), the model turned 27
        # degrees (the way back off the axes)
        ("fx_roll_short", .25, 0, 30, .5, 8, "one", "tube", False, dict(waveEnabled=True, rockFrames=15, rockDegrees=3.0, modelRot={"x": 0, "y": 0, "z": 27})),
        # the roll with NO barrel recoil: the Recoil clip is the roll's alone - no wheel (the pivot below the gun's trunnion),
        # trails spread and the gun raised through Deploy and held through the roll, a lead-in
        ("fx_roll_only", 0, 4, 16, 1.5, 9, None, "tube", True, dict(gunDeployElev=20.0, trailSpreadDeg=30.0, trailFrames=7)),
        # the same alone on two wheels that Spin turns the OTHER way (degrees +360): the wheels roll back by contact all the same
        ("fx_roll_only_forward", 0, 0, 16, 1.0, 12, "ground", "tube", False, dict(degrees=360.0)),
        # ... and with Spin switched off (degrees sent as 0)
        ("fx_roll_spin_off", 0, 0, 16, 1.0, 12, "ground", "tube", False, dict(spinEnabled=False)),
        # only a CRADLE marked: the span is the cradle's, and the gun rolls back from it (no warning)
        ("fx_roll_cradle", 0, 0, 16, .8, 12, "ground", "cradle", False, {}),
        # a tube of four coincident vertices (a zero span): the second warning
        ("fx_roll_point", 0, 0, 16, .8, 12, "ground", "point", False, {}),
        # a round mortar tube, 0.4 across and 4 tall, leaning 2 degrees: its extreme vertices lie on opposite sides of the rim
        # (13% of its length along the ground) - still no direction to roll in: the warning
        ("fx_roll_mortar", 0, 0, 16, .8, 12, "ground", "round", False, {}),
        # a tube raised 70 degrees (a third of its length along the ground): it rolls, level, by 0.8 of the tube's own length
        ("fx_roll_lean", .2, 0, 10, .8, 12, "ground", "lean", False, {}),
        # the gun on a TURRET with a muzzle brake, and a rotor on the roof beside the wheels: the rotor is no wheel - out
        # of the wheels' middle, not turned
        ("fx_roll_turret", .25, 2, 10, .8, 16, "ground", "turret", False, {}),
        # a gun set ACROSS its carriage (the tube along the wheels' axle): the carriage slides sideways, the wheels do not turn
        ("fx_roll_broadside", 0, 0, 16, .8, 12, "ground", "across", False, {}),
        # three tube lengths in eight frames: a wheel turns 1289 degrees in the first frame - the warning
        ("fx_roll_fast", 0, 0, 16, 3.0, 8, "ground", "tube", False, {}),
        # both beside a Deploy clip: the deployed pose held through the barrel's recoil, the roll keyed after it
        ("fx_roll_deploy", .3, 2, 12, .6, 16, "ground", "tube", True, dict(gunDeployElev=25.0, trailSpreadDeg=35.0, trailFrames=9)),
        # NO tube (nothing marked Gun): the warning, the original hierarchy, no Recoil clip
        ("fx_roll_no_gun", .25, 0, 10, .8, 20, "ground", None, False, {}),
        # a tube standing UPRIGHT: no length along the ground - the warning; the barrel's recoil clip without a roll
        ("fx_roll_vertical", .3, 0, 10, .8, 20, "ground", "mortar", False, {}),
        # wheels ABOVE the ground band (propellers marked Wheel): the carriage rolls, no wheel turns
        ("fx_roll_airborne", 0, 0, 16, .6, 10, "air", "tube", False, {}),
        # the longest clip the Lab sends (400 frames) and the largest distance (3 tube lengths)
        ("fx_roll_long", .25, 0, 16, 3.0, 400, "ground", "tube", False, {}),
    ):
        r = Rig(); ma = r.material("Steel", (.4, .4, .45))
        r.node("Hull", mesh=r.mesh("Hull", material=ma), translation=[-1, .5, -1], scale=[2, 1, 2])
        parts = [("Hull", 0, {})]
        if tube == "tube":
            r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[-.125, 1.5, -5], scale=[.25, .25, 4]); parts.append(("Tube", 7, {}))
            r.node("Cradle", mesh=r.mesh("Cradle", material=ma), translation=[-.2, 1.3, -2], scale=[.4, .2, 1.5]); parts.append(("Cradle", 12, {}))
        elif tube == "mortar":
            r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[-.125, 1.5, -.125], scale=[.25, 4, .25]); parts.append(("Tube", 7, {}))
        elif tube == "across":
            r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[1, 1.5, -.125], scale=[4, .25, .25]); parts.append(("Tube", 7, {}))
        elif tube == "cradle":
            r.node("Cradle", mesh=r.mesh("Cradle", material=ma), translation=[-.2, 1.3, -4], scale=[.4, .2, 3]); parts.append(("Cradle", 12, {}))
        elif tube == "point":
            r.node("Dot", mesh=raw_mesh(r, "Dot", ma, [(0.0, 1.6, -2.0)] * 4, [0, 1, 2, 0, 2, 3])); parts.append(("Dot", 7, {}))
        elif tube == "round":
            h = math.radians(2.0) / 2.0   # leaning 2 degrees: the lowest and the highest vertex lie on opposite sides of the rim, 0.54 apart along the ground (13% of the tube)
            r.node("Tube", mesh=ring_hub(r, "Tube", ma, 0.2, 4.0, n=12), translation=[0.0, 1.5, 0.0], rotation=[math.sin(h), 0.0, 0.0, math.cos(h)]); parts.append(("Tube", 7, {}))
        elif tube == "lean":
            # the box's own +z turned to 70 degrees above glTF -z (a turn of -110 degrees about x): Blender +y and up
            h = math.radians(-110.0) / 2.0
            r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[-.125, 1.5, -1], rotation=[math.sin(h), 0.0, 0.0, math.cos(h)], scale=[.25, .25, 4]); parts.append(("Tube", 7, {}))
        elif tube == "turret":
            r.node("Dome", mesh=r.mesh("Dome", material=ma), translation=[-.5, 1.5, -.5], scale=[1, .6, 1]); parts.append(("Dome", 2, {}))
            r.node("Tube", mesh=r.mesh("Tube", material=ma), translation=[-.125, 1.7, -4.5], scale=[.25, .25, 4]); parts.append(("Tube", 7, {}))
            r.node("Brake", mesh=r.mesh("Brake", material=ma), translation=[-.2, 1.62, -4.9], scale=[.4, .4, .4]); parts.append(("Brake", 11, {}))
            r.node("BladeA", mesh=r.mesh("BladeA", material=ma), translation=[.2, 3.0, -.2], scale=[3.0, .04, .4]); parts.append(("BladeA", 8, {}))
            r.node("BladeB", mesh=r.mesh("BladeB", material=ma), translation=[-3.2, 3.0, -.2], scale=[3.0, .04, .4]); parts.append(("BladeB", 8, {}))
            r.node("Hub", mesh=r.mesh("Hub", material=ma), translation=[-.2, 2.6, -.2], scale=[.4, .5, .4]); parts.append(("Hub", 8, {}))
        if wheels:
            lift = 6.0 if wheels == "air" else 0.0
            for x, name in ((1.2, "WheelR"), (-1.4, "WheelL")):
                if wheels == "one" and name == "WheelL": continue
                r.node(name, mesh=r.mesh(name, material=ma), translation=[x, lift, -.4], scale=[.2, .8, .8]); parts.append((name, 1, {}))
        if trails:
            for x, name in ((-.7, "Left"), (.5, "Right")):
                r.node(name, mesh=r.mesh(name, material=ma), translation=[x, .3, 1], scale=[.2, .2, 3]); parts.append((name, 10, {}))
        fields = dict(recoilDist=recoil, recoilLead=lead, recoilFrames=recframes, rollBack=roll, rollFrames=rollframes)
        fields.update(more)
        recipe(out, key, r.write(models, key), parts, **fields)
    # a TRACKED vehicle rolls back with its wheels and belts still: static tracks, and the live conveyor
    tracked("fx_roll_tracks_static", gun=True, tracksStatic=True, rollBack=.8, rollFrames=12)
    tracked("fx_roll_tracks", gun=True, rollBack=.8, rollFrames=12)
    # The conveyor's link bones stay still under the carried body during Recoil, including with wave rock in Spin.
    tracked_roads(out, models, key="fx_roll_tracks_roads", gun=True, rollBack=.8, rollFrames=12)
    tracked_roads(out, models, key="fx_roll_tracks_roads_rock", gun=True, rollBack=.8, rollFrames=12, waveEnabled=True, rockDegrees=3.0, rockFrames=15)
    # ---- stage 3 (step (d), part d4: the rotors)
    # fx_r_rotor: a tilted mast hub (8 degrees about a leaning axis) between two blades; a three-part tail fan on the boom, trimmed
    r = Rig(); ma = r.material("Paint", (0.4, 0.45, 0.3))
    tilt_axis = (1.0, 0.0, 0.25); tl = math.sqrt(sum(x * x for x in tilt_axis)); half = math.radians(8.0) / 2.0
    tilt = [tilt_axis[0] / tl * math.sin(half), tilt_axis[1] / tl * math.sin(half), tilt_axis[2] / tl * math.sin(half), math.cos(half)]
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, 0.0, -1.0), size=2.0, material=ma), scale=[1.5, 1.0, 1.0])
    r.node("Boom", mesh=r.mesh("Boom", material=ma), translation=[1.5, 1.2, -0.15], scale=[6.0, 0.3, 0.3])
    mast = r.node("Mast", mesh=ring_hub(r, "Mast", ma, 0.3, 0.15), translation=[0.1, 2.4, -0.05], rotation=tilt)
    # the mast animated (a turn about a second leaning axis): transform_apply bakes the action's first key, not the node's own
    # rotation, into the hub, and leaves its world at the identity (Blender's dump: the hub's matrix_world after stage 1)
    turn_axis = (0.3, 0.2, 1.0); ql = math.sqrt(sum(x * x for x in turn_axis)); h2 = math.radians(20.0) / 2.0
    turned = [turn_axis[0] / ql * math.sin(h2), turn_axis[1] / ql * math.sin(h2), turn_axis[2] / ql * math.sin(h2), math.cos(h2)]
    a_mast = r.anim("MastTurn"); r.key(a_mast, mast, "rotation", [0.0, 1.0], [tuple(turned), tuple(tilt)])
    r.node("BladeA", mesh=r.mesh("BladeA", material=ma), translation=[0.4, 2.55, -0.2], scale=[4.0, 0.04, 0.4])
    r.node("BladeB", mesh=r.mesh("BladeB", material=ma), translation=[-4.2, 2.55, -0.2], scale=[4.0, 0.04, 0.4])
    r.node("FanHub", mesh=r.mesh("FanHub", at=(-0.075, -0.075, -0.075), size=0.15, material=ma), translation=[7.4, 1.35, 0.3])
    r.node("FanA", mesh=r.mesh("FanA", at=(-0.5, -0.5, -0.5), material=ma), translation=[7.4, 1.35, 0.3], scale=[0.9, 0.08, 0.03])
    r.node("FanB", mesh=r.mesh("FanB", at=(-0.5, -0.5, -0.5), material=ma), translation=[7.4, 1.35, 0.3], scale=[0.08, 0.9, 0.03])
    r.node("Skid", mesh=r.mesh("Skid", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, -0.2, 0.9], scale=[2.0, 0.1, 0.1])
    recipe(out, "fx_r_rotor", r.write(models, "fx_r_rotor"),
           [("Hull", 0, {}), ("Boom", 0, {}), ("BladeA", 8, {}), ("Mast", 8, {}), ("BladeB", 8, {}), ("Mast", 1, {}), ("BladeB", 2, {}),
            ("FanHub", 9, {}), ("FanA", 9, {}), ("FanB", 9, {}), ("Skid", 1, {})],
           tailYawAdj=12.5, tailPitchAdj=-7.25, waveEnabled=True, rockDegrees=5.0, rockFrames=15)
    # fx_r_rotor_forced: the main axle forced to X (axisChoice: the wheels' override too), the tail forced to Z and trimmed
    r = Rig(); ma = r.material("Paint", (0.4, 0.45, 0.3))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, 0.0, -1.0), size=2.0, material=ma))
    r.node("Disc", mesh=r.mesh("Disc", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 2.5, 0.0], scale=[3.0, 0.05, 3.0])
    r.node("Tire", mesh=r.mesh("Tire", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 0.0, 1.2], scale=[0.6, 0.6, 0.2])
    r.node("Fan", mesh=r.mesh("Fan", at=(-0.5, -0.5, -0.5), material=ma), translation=[6.0, 1.5, 0.3], scale=[0.8, 0.8, 0.04])
    recipe(out, "fx_r_rotor_forced", r.write(models, "fx_r_rotor_forced"), [("Hull", 0, {}), ("Disc", 8, {}), ("Tire", 1, {}), ("Fan", 9, {})],
           axisChoice=1, tailAxisChoice=3, tailYawAdj=30.0, tailPitchAdj=10.0)
    # fx_r_rotor_centred: two unit-cube blades the same distance from their mean (min keeps the first: a cube hub, cov = c * I), the
    # tail fan straight above the model's centre (the model centre minus the fan's has no horizontal part)
    r = Rig(); ma = r.material("Paint", (0.4, 0.45, 0.3))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, -1.0, -1.0), size=2.0, material=ma))
    r.node("BladeL", mesh=r.mesh("BladeL", at=(-0.5, -0.5, -0.5), material=ma), translation=[-3.0, 2.5, 0.0])
    r.node("BladeR", mesh=r.mesh("BladeR", at=(-0.5, -0.5, -0.5), material=ma), translation=[3.0, 2.5, 0.0])
    r.node("Fan", mesh=r.mesh("Fan", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 4.0, 0.0], scale=[0.6, 0.6, 0.05])
    recipe(out, "fx_r_rotor_centred", r.write(models, "fx_r_rotor_centred"), [("Hull", 0, {}), ("BladeL", 8, {}), ("BladeR", 8, {}), ("Fan", 9, {})])
    # fx_r_rotor_point: the hub a single vertex (a POINTS primitive), listed second and strictly nearest the blades' mean
    r = Rig(); ma = r.material("Paint", (0.4, 0.45, 0.3))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, 0.0, -1.0), size=2.0, material=ma))
    r.node("BladeL", mesh=r.mesh("BladeL", at=(-0.5, -0.5, -0.5), material=ma), translation=[-3.0, 2.5, 0.0], scale=[2.0, 0.05, 0.4])
    r.node("BladeR", mesh=r.mesh("BladeR", at=(-0.5, -0.5, -0.5), material=ma), translation=[3.0, 2.7, 0.4], scale=[2.0, 0.05, 0.4])
    r.meshes.append({"name": "Pin", "primitives": [{"attributes": {"POSITION": r.b.accessor([(0.0, 2.6, 0.1)], "f", "VEC3")}, "mode": 0, "material": ma}]})
    r.node("Pin", mesh=len(r.meshes) - 1)
    recipe(out, "fx_r_rotor_point", r.write(models, "fx_r_rotor_point"), [("Hull", 0, {}), ("BladeL", 8, {}), ("Pin", 8, {}), ("BladeR", 8, {})])
    # fx_r_tail_only: a tail fan and no main rotor
    r = Rig(); ma = r.material("Paint", (0.4, 0.45, 0.3))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, 0.0, -1.0), size=2.0, material=ma))
    r.node("Fan", mesh=r.mesh("Fan", at=(-0.5, -0.5, -0.5), material=ma), translation=[5.0, 1.2, -0.4], scale=[0.7, 0.7, 0.04])
    recipe(out, "fx_r_tail_only", r.write(models, "fx_r_tail_only"), [("Hull", 0, {}), ("Fan", 9, {})])
    # ---- stage 3 (step (d), part d5: the oars)
    # fx_r_oars: two parts, three raked oars per bank, no roll; a missing name; the starboard part also a wheel
    def oars_model(key):
        r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
        r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.8), size=1.6, material=ma), scale=[2.5, 1.0, 1.0])
        r.node("OarsA", mesh=oar_bank(r, "OarsA", ma, [(k * 1.0, 1, 0.3, 0.25, False) for k in range(3)] + [(5.0, 1, -0.9, 0.25, False)]))
        r.node("OarsB", mesh=oar_bank(r, "OarsB", ma, [(k * 1.0 + 0.1, -1, 0.3, 0.25, False) for k in range(3)]))
        return r.write(models, key)
    recipe(out, "fx_r_oars", oars_model("fx_r_oars"), [("Hull", 0, {}), ("OarsA", 13, {}), ("OarsB", 13, {}), ("GhostOar", 13, {}), ("OarsB", 1, {})],
           oarBladeRollDeg=0.0, oarPivotPct=30.0, oarLengthPct=100.0)
    # fx_r_oars_roll: one part, both banks, listed twice; roll 25, pivot 60, length 150; the node 1e-7 off the identity (its world
    # after stage 1 is still the identity - Blender's dump -, so the rewrite's inverse is the identity's)
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.8), size=1.6, material=ma), scale=[2.5, 1.0, 1.0])
    r.node("Bank", mesh=oar_bank(r, "Bank", ma, [(0.0, 1, 0.2, 0.3, False), (1.1, 1, 0.25, 0.3, False), (0.05, -1, 0.2, 0.3, False), (1.15, -1, 0.25, 0.3, False)]),
           translation=[1e-7, 0.0, 0.0])
    recipe(out, "fx_r_oars_roll", r.write(models, "fx_r_oars_roll"), [("Hull", 0, {}), ("Bank", 13, {}), ("Bank", 13, {})],
           oarBladeRollDeg=25.0, oarPivotPct=60.0, oarLengthPct=150.0)
    # fx_r_oars_odd: vertical oars on one bank, only rings on the other; the pivot and length dials clamped
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.8), size=1.6, material=ma), scale=[2.5, 1.0, 1.0])
    r.node("Poles", mesh=oar_bank(r, "Poles", ma, [(0.0, 1, 0.0, 0.0, True), (1.2, 1, 0.0, 0.0, True)]))
    r.node("Rings", mesh=oar_rings(r, "Rings", ma, [(0.0, -1), (1.2, -1)]))
    recipe(out, "fx_r_oars_odd", r.write(models, "fx_r_oars_odd"), [("Hull", 0, {}), ("Poles", 13, {}), ("Rings", 13, {})],
           oarBladeRollDeg=10.0, oarPivotPct=120.0, oarLengthPct=10.0)
    # fx_r_oars_ghost: only a missing oar name
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.8), size=1.6, material=ma))
    recipe(out, "fx_r_oars_ghost", r.write(models, "fx_r_oars_ghost"), [("Hull", 0, {}), ("GhostOar", 13, {})])
    # ---- the oars of a hull along Y (2026-12-23, the Galliot): the beam axis follows the hull's length axis - the 'Hull length
    # axis' dial, else the longer horizontal extent of the parts that are not oars. Each fx_r_oars_y* is its twin above turned a
    # quarter turn (quarter_turn: the same bits, so the turned rig must be the twin's rig turned - the same rake, the same pivot
    # distances, the same count); the hull's box is the twin's turned too: 1.6 along X, 4.0 along Y. The drill MEASURES that claim
    # on the exported files (oar_twins.py: every Oar_ bone's place, its axis at rest and at every key, against the twin's turned).
    # fx_r_oars also marks OarsB a wheel and the turned fixtures do not: the oar bones are what is compared.
    def hull_y(r, ma): r.node("Hull", mesh=r.mesh("Hull", at=(-0.8, 0.0, -1.1), size=1.6, material=ma), scale=[1.0, 1.0, 2.5])
    def hull_x(r, ma): r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.8), size=1.6, material=ma), scale=[2.5, 1.0, 1.0])
    def oars_y_model(key, hull, turn, across=()):
        r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
        if hull is not None: hull(r, ma)
        r.node("OarsA", mesh=oar_bank(r, "OarsA", ma, [(k * 1.0, 1, 0.3, 0.25, False) for k in range(3)] + [(5.0, 1, -0.9, 0.25, False)], turn=turn))
        r.node("OarsB", mesh=oar_bank(r, "OarsB", ma, [(k * 1.0 + 0.1, -1, 0.3, 0.25, False) for k in range(3)] + list(across), turn=turn))
        return r.write(models, key)
    # fx_r_oars_yhull: fx_r_oars turned (auto: the hull's box is longer along Y)
    recipe(out, "fx_r_oars_yhull", oars_y_model("fx_r_oars_yhull", hull_y, True), [("Hull", 0, {}), ("OarsA", 13, {}), ("OarsB", 13, {}), ("GhostOar", 13, {})],
           oarBladeRollDeg=0.0, oarPivotPct=30.0, oarLengthPct=100.0)
    # fx_r_oars_yhull_roll: fx_r_oars_roll turned, listed twice as it is (the roll's outboard axis and its angle's bank sign, the
    # pivot, the length), without the twin's 1e-7 node offset; the stroke keyed with every dial
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2)); hull_y(r, ma)
    r.node("Bank", mesh=oar_bank(r, "Bank", ma, [(0.0, 1, 0.2, 0.3, False), (1.1, 1, 0.25, 0.3, False), (0.05, -1, 0.2, 0.3, False), (1.15, -1, 0.25, 0.3, False)], turn=True))
    recipe(out, "fx_r_oars_yhull_roll", r.write(models, "fx_r_oars_yhull_roll"), [("Hull", 0, {}), ("Bank", 13, {}), ("Bank", 13, {})],
           oarBladeRollDeg=25.0, oarPivotPct=60.0, oarLengthPct=150.0, oarFrames=24, oarSweepDeg=48, oarDipDeg=12, oarLiftDeg=15, oarRakeDeg=-20)
    # fx_r_oars_roll_keyed: fx_r_oars_yhull_roll's twin along X - the same banks unturned, the same dials. fx_r_oars_roll is NOT
    # that twin (its node is 1e-7 off and its stroke is the default one), so the pair oar_twins.py holds is this one
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2)); hull_x(r, ma)
    r.node("Bank", mesh=oar_bank(r, "Bank", ma, [(0.0, 1, 0.2, 0.3, False), (1.1, 1, 0.25, 0.3, False), (0.05, -1, 0.2, 0.3, False), (1.15, -1, 0.25, 0.3, False)]))
    recipe(out, "fx_r_oars_roll_keyed", r.write(models, "fx_r_oars_roll_keyed"), [("Hull", 0, {}), ("Bank", 13, {}), ("Bank", 13, {})],
           oarBladeRollDeg=25.0, oarPivotPct=60.0, oarLengthPct=150.0, oarFrames=24, oarSweepDeg=48, oarDipDeg=12, oarLiftDeg=15, oarRakeDeg=-20)
    # fx_r_oars_roll_wave: the same model with the wave on and the dial on Auto - ONE dial read by two rules. The oars measure the
    # hull without its oars (4.00 along X: banks split along Y, no "hull: runs along Y" line); the rock measures every part, and
    # with the oars the model is 6.51 across (its line says "auto (Y longer"). The drill requires both lines of this job
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2)); hull_x(r, ma)
    r.node("Bank", mesh=oar_bank(r, "Bank", ma, [(0.0, 1, 0.2, 0.3, False), (1.1, 1, 0.25, 0.3, False), (0.05, -1, 0.2, 0.3, False), (1.15, -1, 0.25, 0.3, False)]))
    recipe(out, "fx_r_oars_roll_wave", r.write(models, "fx_r_oars_roll_wave"), [("Hull", 0, {}), ("Bank", 13, {})],
           oarBladeRollDeg=25.0, oarPivotPct=60.0, oarLengthPct=150.0, frames=15, oarFrames=24, waveEnabled=True, rockDegrees=3, rockFrames=60)
    # fx_r_oars_yhull_odd: fx_r_oars_odd turned (vertical oars: no beam component, the pivot snapped to a vertex by its X distance)
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2)); hull_y(r, ma)
    r.node("Poles", mesh=oar_bank(r, "Poles", ma, [(0.0, 1, 0.0, 0.0, True), (1.2, 1, 0.0, 0.0, True)], turn=True))
    r.node("Rings", mesh=oar_rings(r, "Rings", ma, [(0.0, -1), (1.2, -1)], turn=True))
    recipe(out, "fx_r_oars_yhull_odd", r.write(models, "fx_r_oars_yhull_odd"), [("Hull", 0, {}), ("Poles", 13, {}), ("Rings", 13, {})],
           oarBladeRollDeg=10.0, oarPivotPct=120.0, oarLengthPct=10.0)
    # fx_r_oars_forced_y: the turned banks beside a hull whose box is longer along X - the dial (Y) names the hull's run. One more
    # oar lies EXACTLY across the hull (rake 0 at a dyadic place: its PC1 has no component along the hull at all, and its beam
    # component is far from zero): its pivot is still on its own axis - the "parallel to the hull" test reads the beam component,
    # X here (a plant that read Y's snapped this pivot to a vertex and was caught by nothing before this oar)
    recipe(out, "fx_r_oars_forced_y", oars_y_model("fx_r_oars_forced_y", hull_x, True, across=[(3.5, -1, 0.0, 0.25, False)]), [("Hull", 0, {}), ("OarsA", 13, {}), ("OarsB", 13, {})],
           oarBladeRollDeg=0.0, oarPivotPct=30.0, oarLengthPct=100.0, rockAxisChoice=2)
    # fx_r_oars_forced_x: the banks as fx_r_oars has them beside a hull whose box is longer along Y - the dial (X) names it
    recipe(out, "fx_r_oars_forced_x", oars_y_model("fx_r_oars_forced_x", hull_y, False), [("Hull", 0, {}), ("OarsA", 13, {}), ("OarsB", 13, {})],
           oarBladeRollDeg=0.0, oarPivotPct=30.0, oarLengthPct=100.0, rockAxisChoice=1)
    # fx_r_oars_alone: the banks of fx_r_oars and nothing else - no part to measure a hull on, so X as before. The banks' own box
    # is longer along Y (5.76 along X, 6.48 along Y): a rule that measured the oars would call this hull Y
    recipe(out, "fx_r_oars_alone", oars_y_model("fx_r_oars_alone", None, False), [("OarsA", 13, {}), ("OarsB", 13, {})],
           oarBladeRollDeg=0.0, oarPivotPct=30.0, oarLengthPct=100.0)
    # fx_r_oars_centre / fx_r_oars_yhull_centre: an island EXACTLY on the beam centre (a ring on the centre line between two
    # mirrored banks, whose extents' midpoint is exactly zero): it belongs to the +1 bank on both hulls - y >= centre on the hull
    # along X, x <= centre on the hull along Y (the turned model's centre is the negation)
    for key, hull, turn in (("fx_r_oars_centre", hull_x, False), ("fx_r_oars_yhull_centre", hull_y, True)):
        r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2)); hull(r, ma)
        r.node("Bank", mesh=oar_bank(r, "Bank", ma, [(0.0, 1, 0.25, 0.3, False), (1.0, 1, 0.25, 0.3, False), (0.0, -1, 0.25, 0.3, False), (1.0, -1, 0.25, 0.3, False)], turn=turn))
        r.node("Mid", mesh=oar_rings(r, "Mid", ma, [(0.5, 0)], turn=turn))
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Bank", 13, {}), ("Mid", 13, {})], oarBladeRollDeg=0.0, oarPivotPct=30.0, oarLengthPct=100.0)
    # fx_r_oars_args: the oar dials as the Lab never writes them (post-edited by --exits)
    recipe(out, "fx_r_oars_args", oars_model("fx_r_oars_args"), [("Hull", 0, {}), ("OarsA", 13, {}), ("OarsB", 13, {})], sub="recipes_exit")
    # fx_r_oars_split: shafts and blades in two parts (clusters across parts), roll 15, length 130; a one-vertex island; ring stubs
    # beside a vertical pole on the other bank, placed against the merge eps's grid (eps computed here as the script will: 0.00786 x
    # the oar points' diagonal - the pole and the stubs stay inside the other points' x range, so their x does not move it)
    raked = [(0.0, 1, 0.3, 0.25, False), (1.0, 1, 0.3, 0.25, False), (2.0, 1, 0.3, 0.25, False)]
    pts = []
    for oars_, parts_ in ((raked + [(0.5, -1, 0.0, 0.0, True)], ("pole", "ring")), (raked, ("blade",))):
        pp = []; ii = []
        for x, side, rake, lift, vertical in oars_:
            lock = (x, 1.25, -side * 0.875)
            dd = (0.0, 1.0, 0.0) if vertical else _norm((rake, -lift, -side * 1.0))
            aa = _norm(_cross(dd, (0.0, 0.0, 1.0) if vertical else (0.0, 1.0, 0.0))); bb = _cross(aa, dd)
            mul = lambda v, s: tuple(t * s for t in v)
            if "pole" in parts_: _slab(pp, ii, tuple(lock[i] + dd[i] * 0.75 for i in range(3)), mul(dd, 1.5), mul(aa, 0.03125), mul(bb, 0.03125))
            if "blade" in parts_: _slab(pp, ii, tuple(lock[i] + dd[i] * 2.25 for i in range(3)), mul(dd, 0.25), mul(aa, 0.125), mul(bb, 0.0078125))
            if "ring" in parts_: _slab(pp, ii, lock, (0.015625, 0.0, 0.0), (0.0, 0.015625, 0.0), (0.0, 0.0, 0.015625))
        pts += pp
    lo = [min(p[k] for p in pts) for k in range(3)]; hi = [max(p[k] for p in pts) for k in range(3)]
    eps = 0.00786 * math.sqrt(sum((hi[k] - lo[k]) ** 2 for k in range(3)))
    # the vertical bank: its pole direction exactly (0, 0, 1) in Blender, e1 = (0, 1, 0), e2 = (-1, 0, 0), so an island's v = -x and its
    # cell int(-x / eps) (toward zero: cell c holds v in ((c - 1) eps, c eps] for c <= 0). The pole at v = (c - 0.1) eps; stub A at
    # (c - 1.25) eps - the next cell, 1.15 eps away: rejected; stub B at (c - 2.15) eps - the cell after, 0.9 eps from A: merged
    c = -round(0.5 / eps)
    vert = [((0.1 - c) * eps, -1, 0.0, 0.0, True)]
    r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.8), size=1.6, material=ma), scale=[2.5, 1.0, 1.0])
    r.node("Shafts", mesh=oar_bank(r, "Shafts", ma, raked + vert, parts=("pole", "ring")))
    r.node("Blades", mesh=oar_bank(r, "Blades", ma, raked, parts=("blade",)))
    r.node("Stubs", mesh=oar_rings(r, "Stubs", ma, [((1.25 - c) * eps, -1), ((2.15 - c) * eps, -1)]))
    r.meshes.append({"name": "Dot", "primitives": [{"attributes": {"POSITION": r.b.accessor([(2.5, 1.25, -2.0)], "f", "VEC3")}, "mode": 0, "material": ma}]})
    r.node("Dot", mesh=len(r.meshes) - 1)
    recipe(out, "fx_r_oars_split", r.write(models, "fx_r_oars_split"), [("Hull", 0, {}), ("Shafts", 13, {}), ("Blades", 13, {}), ("Stubs", 13, {}), ("Dot", 13, {})],
           oarBladeRollDeg=15.0, oarPivotPct=40.0, oarLengthPct=130.0)
    # fx_r_oars_inf: the roll as the Lab never writes it (post-edited by --exits)
    recipe(out, "fx_r_oars_inf", oars_model("fx_r_oars_inf"), [("Hull", 0, {}), ("OarsA", 13, {}), ("OarsB", 13, {})], sub="recipes_exit")
    # ---- stage 4 (step (e), part e1)
    def wheeled(key, sub="recipes", mid=False, anim=False, **fields):
        r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
        r.node("Hull", mesh=r.mesh("Hull", at=(-1.5, 0.0, -1.0), size=2.0, material=ma), scale=[1.5, 1.0, 1.0])
        for i, (x, z) in enumerate(((1.6, 1.2), (-1.6, 1.2), (1.6, -1.2), (-1.6, -1.2))):
            r.node("W%d" % i, mesh=r.mesh("W%d" % i, at=(-0.5, -0.5, -0.5), material=ma), translation=[x, 0.0, z], scale=[0.8 if i < 2 else 0.6, 0.8 if i < 2 else 0.6, 0.25])
        r.node("Belt", mesh=r.mesh("Belt", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, -0.3, 1.25], scale=[4.0, 0.1, 0.2])
        parts = [("Hull", 0, {})] + [("W%d" % i, 1, {}) for i in range(4)] + [("Belt", 6, {})]
        if mid:   # road wheels between the carriers on each side
            for i, z in ((4, 1.2), (5, -1.2)):
                r.node("W%d" % i, mesh=r.mesh("W%d" % i, at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, -0.1, z], scale=[0.5, 0.5, 0.25])
                parts.append(("W%d" % i, 1, {}))
        if anim:  # an animated body part: frame_set moves it, and nothing else in the job evaluates it
            an = r.node("Mast", mesh=r.mesh("Mast", at=(-0.2, 1.0, -0.2), size=0.4, material=ma))
            ak = r.anim("Sway"); r.key(ak, an, "translation", [0.0, 2.0], [(0.0, 0.0, 0.0), (0.3, 0.0, 0.0)])
            parts.append(("Mast", 19, {}))   # PRESERVE: its own mesh through the join, so it keeps its action (a body part joins into the hull and loses it)
        recipe(out, key, r.write(models, key), parts, sub=sub, **fields)
    wheeled("fx_e_rock", waveEnabled=True, rockDegrees=4.0, rockFrames=24, rockAxisChoice=1, rockHeading=30.0, rockPitchDeg=3.0,
            rockPitchCycles=3, rockRollCycles=2, rockPitchPhase=45.0, tracksStatic=True)
    wheeled("fx_e_speeds", sub="recipes_exit", mid=True, anim=True, tracksStatic=True)
    wheeled("fx_e_rockdefault", sub="recipes_exit", waveEnabled=True, rockDegrees=3.0, rockFrames=24, rockAxisChoice=2, tracksStatic=True)
    # fx_e_ground: a 10-long, 1-high hull, two big wheels on the ground, a small one at 0.07 above it (under the undeformed band 0.15);
    # the rock pitches 3 degrees (full at the clip's end, phase 90): the deformed bounds drop the band below the small wheel
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.5), material=ma), scale=[10.0, 1.0, 2.0])
    r.node("Big0", mesh=r.mesh("Big0", at=(-0.5, 0.0, -0.5), material=ma), translation=[3.0, 0.0, 1.2], scale=[0.8, 0.8, 0.2])
    r.node("Big1", mesh=r.mesh("Big1", at=(-0.5, 0.0, -0.5), material=ma), translation=[-3.0, 0.0, 1.2], scale=[0.8, 0.8, 0.2])
    r.node("Small", mesh=r.mesh("Small", at=(-0.5, 0.0, -0.5), material=ma), translation=[0.0, 0.07, 1.2], scale=[0.3, 0.3, 0.2])
    recipe(out, "fx_e_ground", r.write(models, "fx_e_ground"), [("Hull", 0, {}), ("Big0", 1, {}), ("Big1", 1, {}), ("Small", 1, {})],
           waveEnabled=True, rockDegrees=0.5, rockPitchDeg=3.0, rockFrames=15, rockPitchPhase=90.0)
    # fx_e_groundeval{,_dense,_off}: the ground band reads the depsgraph's pose from the last frame_set, BEFORE the last rock sample is assigned.
    # That sample brings the original pose back to rest, but the evaluated hull is still tilted below the wheels.
    # The two-frame case also replaces several keys at the last frame; the no-rock control must keep rolling contact.
    for key, nf, wave in (("fx_e_groundeval", 15, True), ("fx_e_groundeval_dense", 2, True), ("fx_e_groundeval_off", 15, False)):
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Big0", 1, {}), ("Big1", 1, {}), ("Small", 1, {})],
               frames=nf, waveEnabled=wave, rockDegrees=0.0, rockPitchDeg=20.0, rockFrames=nf, rockPitchPhase=0.0)
    # fx_e_rock2: the hull longer along Blender Y (glTF z), heading 0, roll 2 / pitch 4 cycles over rock frames 10 under a 30-frame Spin
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.5), material=ma), scale=[2.0, 1.0, 6.0])
    for i, z in enumerate((2.0, -2.0)):
        r.node("W%d" % i, mesh=r.mesh("W%d" % i, at=(-0.5, -0.5, -0.5), material=ma), translation=[1.3, 0.3, z], scale=[0.2, 0.6, 0.6])
    recipe(out, "fx_e_rock2", r.write(models, "fx_e_rock2"), [("Hull", 0, {}), ("W0", 1, {}), ("W1", 1, {})],
           frames=30, waveEnabled=True, rockDegrees=4.0, rockPitchDeg=2.0, rockFrames=10, rockRollCycles=2, rockPitchCycles=4, rockPitchPhase=0.01)
    # fx_e_rock3: a hull and nothing else - the rock, no wheels; the auto axis turned by 15 degrees
    r = Rig(); ma = r.material("Paint", (0.5, 0.5, 0.5))
    r.node("Hull", mesh=r.mesh("Hull", at=(-0.5, 0.0, -0.5), material=ma), scale=[5.0, 1.0, 2.0])
    recipe(out, "fx_e_rock3", r.write(models, "fx_e_rock3"), [("Hull", 0, {})], waveEnabled=True, rockDegrees=2.0, rockFrames=20, rockHeading=15.0)
    wheeled("fx_e_long", sub="recipes_exit", tracksStatic=True)
    # ---- stage 4 e2: rowing, the separate Furl stance, and explicit Spin holds
    for key, rock, wheels in (("fx_e2_rowing", True, True), ("fx_e2_rowing_still", False, False)):
        r = Rig(); ma = r.material("Wood", (0.5, 0.35, 0.2))
        r.node("Hull", mesh=r.mesh("Hull", at=(-2, 0, -1), material=ma), scale=[4, 1, 2])
        r.node("Oars", mesh=oar_bank(r, "Oars", ma, [(0, 1, .3, .2, False), (1.1, 1, -.2, .4, False), (.1, -1, .3, .2, False), (1.2, -1, -.2, .4, False)]))
        parts = [("Hull", 0, {}), ("Oars", 13, {})]
        if wheels:
            r.node("Wheel", mesh=r.mesh("Wheel", at=(-.5, -.5, -.5), material=ma), translation=[0, .2, 2], scale=[.7, .7, .1])
            parts.append(("Wheel", 1, {}))
        recipe(out, key, r.write(models, key), parts, frames=15, oarFrames=24, oarSweepDeg=48, oarDipDeg=12,
               oarLiftDeg=15, oarRakeDeg=-20, waveEnabled=rock, rockDegrees=3, rockFrames=60)

    def stance(key, sail=True, flag=True, fold=True, wheel=False, collide=False, banner=False, sub="recipes", **fields):
        r = Rig(); ma = r.material("Canvas", (.7, .65, .5))
        r.node("Hull", mesh=r.mesh("Hull", at=(-2, 0, -1), material=ma), scale=[4, 1, 2])
        parts = [("Hull", 0, {})]
        if sail:
            r.node("Canvas", mesh=r.mesh("Canvas", at=(-.5, 1, -1), size=2, material=ma), scale=[.03, 1.5, 2])
            parts.append(("Canvas", 14, {}))  # yard along Blender Y, not X
        if flag:
            r.node("Banner", mesh=r.mesh("Banner", at=(-.5, 3, -.5), material=ma), scale=[.03, 1, 2])
            parts.append(("Banner", 17, {}))
        if banner:   # "Wimpel", marked Banner (30): a streamer high at the other end, above the flag part - it moves the flags' box and hinge
            r.node("Wimpel", mesh=r.mesh("Wimpel", at=(1.2, 4.5, .4), material=ma), scale=[.5, .4, .03])
            parts.append(("Wimpel", 30, {}))
            # a name the Flag role lists too stays a flag (the Flag bone); a name the scene has not is the flags' own WARN
            if flag: parts.append(("Banner", 30, {}))
            parts.append(("GhostWimpel", 30, {}))
        if wheel:
            r.node("Wheel", mesh=r.mesh("Wheel", at=(-.5, -.5, -.5), material=ma), translation=[2, .2, 1.3], scale=[.6, .6, .1])
            parts.append(("Wheel", 1, {}))
        if collide:
            mast = r.node("Mast", mesh=r.mesh("Mast", at=(-.1, 0, -.1), size=.2, material=ma))
            parts.append(("Mast", 19, {}))
            for clip in ("Spin", "Furl"):
                ak = r.anim(clip); r.key(ak, mast, "translation", [0, 1], [(0, 0, 0), (.2, 0, 0)])
        recipe(out, key, r.write(models, key), parts, sub=sub, sailFoldIdle=fold, **fields)

    stance("fx_e2_stances", wheel=True, sailFoldFrames=8, sailFoldAngleDeg=360, sailFoldSag=.98, sailFoldReverse=True,
           flagFoldOn=True, flagFoldDeg=-90, flagFoldFrames=13)
    stance("fx_e2_sail_strike", flag=False, fold=False)
    stance("fx_e2_sail_curl", flag=False, sailFoldFrames=7, sailFoldAngleDeg=180, sailFoldSag=.5)
    # the same curl with the Sail row's 2-sided box unticked (2026-12-18): the fold chain, its bands and the Furl clip on a canvas
    # the export leaves as authored - and no mesh at all to double
    stance("fx_e2_sail_curl_single", flag=False, sailFoldFrames=7, sailFoldAngleDeg=180, sailFoldSag=.5, sailSingleSided=True)
    stance("fx_e2_flag_flying", sail=False, fold=False)
    stance("fx_e2_flag_fold", sail=False, wheel=True, flagFoldOn=True, flagFoldDeg=110, flagFoldFrames=6)
    # the Banner role (banners=, 2026-12-15): flags on the Banner bone. Since 2026-12-26 always shown unless bannerHide: a child of
    # the body bone, out of the flags' box, hinge and keys
    stance("fx_e2_banner_flying", sail=False, fold=False, banner=True)
    stance("fx_e2_banner_fold", sail=False, wheel=True, banner=True, flagFoldOn=True, flagFoldDeg=110, flagFoldFrames=6)
    stance("fx_e2_banner_alone", sail=False, flag=False, fold=False, banner=True)
    # ... where the flags' dials find nothing to act on: Fold mode with no flag, and a curled sail whose Furl clip names no flags
    stance("fx_e2_banner_alone_fold", sail=False, flag=False, fold=False, wheel=True, banner=True, flagFoldOn=True, flagFoldDeg=110, flagFoldFrames=6)
    stance("fx_e2_banner_sail", flag=False, banner=True, sailFoldFrames=7, sailFoldAngleDeg=180, sailFoldSag=.5)
    # ... and hidden while moving (bannerHide -> bannerhide=on): a child of the Flag bone, as every banner was before 2026-12-26
    stance("fx_e2_banner_flying_hide", sail=False, fold=False, banner=True, bannerHide=True)
    stance("fx_e2_banner_fold_hide", sail=False, wheel=True, banner=True, bannerHide=True, flagFoldOn=True, flagFoldDeg=110, flagFoldFrames=6)
    stance("fx_e2_banner_alone_hide", sail=False, flag=False, fold=False, banner=True, bannerHide=True)
    stance("fx_e2_banner_stances_hide", wheel=True, banner=True, bannerHide=True, sailFoldFrames=8, sailFoldAngleDeg=360, sailFoldSag=.98, sailFoldReverse=True,
           flagFoldOn=True, flagFoldDeg=-90, flagFoldFrames=13)
    # Fix inside-out leaves a canvas mesh alone by its vertex group: the script's own line for the Banner group (the C# shares one test)
    stance("fx_e2_banner_insideout", sail=False, fold=False, banner=True, fixInsideOut=True)
    stance("fx_e2_banner_stances", wheel=True, banner=True, sailFoldFrames=8, sailFoldAngleDeg=360, sailFoldSag=.98, sailFoldReverse=True,
           flagFoldOn=True, flagFoldDeg=-90, flagFoldFrames=13)
    stance("fx_e2_action_names", fold=False, collide=True)
    stance("fx_e2_clamps", flag=False, sub="recipes_exit")
    r = Rig(); ma = r.material("Hull"); r.node("Hull", mesh=r.mesh("Hull", material=ma))
    recipe(out, "fx_e2_missing", r.write(models, "fx_e2_missing"), [("Hull", 0, {}), ("GhostSail", 14, {}), ("GhostFlag", 17, {})],
           sailFoldIdle=True, flagFoldOn=True, flagFoldDeg=-90)
    # fx_r_missing_rotor: a tail rotor name the scene has not - find()'s exit in stage 3, after the main rotor measured
    r = Rig(); ma = r.material("Paint", (0.4, 0.45, 0.3))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, 0.0, -1.0), size=2.0, material=ma))
    r.node("Disc", mesh=r.mesh("Disc", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 2.5, 0.0], scale=[3.0, 0.05, 3.0])
    recipe(out, "fx_r_missing_rotor", r.write(models, "fx_r_missing_rotor"), [("Hull", 0, {}), ("Disc", 8, {}), ("GhostFan", 9, {})], sub="recipes_exit")
    # fx_r_tail_args: the tail's own axis and trim dials as the Lab never writes them (post-edited by --exits)
    r = Rig(); ma = r.material("Paint", (0.4, 0.45, 0.3))
    r.node("Hull", mesh=r.mesh("Hull", at=(-1.0, 0.0, -1.0), size=2.0, material=ma))
    r.node("Disc", mesh=r.mesh("Disc", at=(-0.5, -0.5, -0.5), material=ma), translation=[0.0, 2.5, 0.0], scale=[3.0, 0.05, 3.0])
    r.node("Fan", mesh=r.mesh("Fan", at=(-0.5, -0.5, -0.5), material=ma), translation=[6.0, 1.5, 0.3], scale=[0.8, 0.8, 0.04])
    recipe(out, "fx_r_tail_args", r.write(models, "fx_r_tail_args"), [("Hull", 0, {}), ("Disc", 8, {}), ("Fan", 9, {})], sub="recipes_exit")
    # names files as Python reads them: a line wrapped in \x1c..\x1f (str.strip() takes them), and one starting with a BOM (kept: the
    # wheel is not found - the exit)
    io_w = os.path.join(models, "names_ws.txt"); open(io_w, "w", encoding="utf-8", newline="\n").write("\x1cTire\x1f\n")
    io_b = os.path.join(models, "names_bom.txt"); open(io_b, "w", encoding="utf-8", newline="\n").write("\ufeffTire\n")
    for key in ("fx_r_names_ws", "fx_r_names_bom", "fx_d_names_empty", "fx_d_names_dir", "fx_d_dial_before_names"):
        r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
        r.node("Hull", mesh=r.mesh("Hull", material=ma)); r.node("Tire", mesh=r.mesh("Tire", at=(3.0, 0.0, 0.0), material=ma))
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Tire", 1, {})], sub="recipes_exit")
    # the missing-part exits in stage 3 (find): a turret name, a trail name the scene has not
    for key, role in (("fx_r_missing_turret", 2), ("fx_r_missing_trail", 10)):
        r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
        r.node("Hull", mesh=r.mesh("Hull", material=ma)); r.node("Part", mesh=r.mesh("Part", at=(3.0, 0.0, 0.0), material=ma))
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Part", role, {}), ("Ghost", role, {})], sub="recipes_exit")
    # The dials read among the names, plus tagged-file failures. Invalid UTF-8 escapes from positional namelist(),
    # but the reduce tags catch it and print VEHICLE ERROR. Earlier positional/tag errors must win over later files.
    for key in ("fx_d_trail_frames", "fx_d_gun_pivot", "fx_x_default_names_dir", "fx_x_shroud_names_dir", "fx_x_window_names_dir",
                "fx_d_dial_before_tag_names", "fx_x_tag_before_bad_names", "fx_d_pos_names_utf8", "fx_x_tag_names_utf8"):
        r = Rig(); ma = r.material("Steel", (0.4, 0.4, 0.45))
        r.node("Hull", mesh=r.mesh("Hull", material=ma)); r.node("Tire", mesh=r.mesh("Tire", at=(3.0, 0.0, 0.0), material=ma))
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Tire", 1, {})], sub="recipes_exit")
    with open(os.path.join(models, "names_bad_utf8.txt"), "wb") as f:
        f.write(b"\xff")
    # brightness on three material chains
    r = Rig(); img = r.image("Albedo", rgb=(120, 80, 40)); tex = r.texture(img)
    flat = r.material("Flat", (0.6, 0.4, 0.2)); direct = r.material("Direct", (1.0, 1.0, 1.0), texture=tex); tint = r.material("Tint", (0.5, 0.25, 0.9), texture=tex)
    r.node("A", mesh=r.mesh("A", material=flat)); r.node("B", mesh=r.mesh("B", at=(3.0, 0.0, 0.0), material=direct)); r.node("C", mesh=r.mesh("C", at=(6.0, 0.0, 0.0), material=tint))
    recipe(out, "fx_b_bright", r.write(models, "fx_b_bright"), [("A", 0, {}), ("B", 0, {}), ("C", 0, {})], model1Bright=1.5)

    # Stage 5: finishing role exclusions, XOR flips, attributes, evaluated bounds, materials and action ranges.
    # fx_f_*_single (2026-12-18, the Sail and Rudder rows' 2-sided box unticked: saildouble=off / rudderdouble=off) are fx_f_roles'
    # and fx_f_global's model again: _sail_single leaves the canvas (the banner, a flag, and the rudder still doubled), _rudder_single
    # the rudder, _both_single both (the banner alone is doubled), _global_single both under the Double-sided switch (the hull, the
    # Flip part, the banner and the rigging on the Sail bone doubled; the canvas and the rudder left beside the oars and Preserve)
    single_of = {"fx_f_sail_single": {"sailSingleSided": True}, "fx_f_rudder_single": {"rudderSingleSided": True},
                 "fx_f_both_single": {"sailSingleSided": True, "rudderSingleSided": True},
                 "fx_f_global_single": {"sailSingleSided": True, "rudderSingleSided": True}}
    for key, global_double, fix in (("fx_f_roles", False, True), ("fx_f_global", True, True), ("fx_f_xor", False, True), ("fx_f_layers", True, False),
                                    ("fx_f_sail_single", False, True), ("fx_f_rudder_single", False, True), ("fx_f_both_single", False, True),
                                    ("fx_f_global_single", True, True)):
        r = Rig(); ma = r.material("Paint", (.5, .4, .3)); parts = []
        for name, role, at, scale in (("Hull", 0, (-2, 0, -1), [4, 1, 2]), ("Flip", 20, (2, 0, -1), [2, 1, 1])):
            mi = r.mesh(name, material=ma, colors=key == "fx_f_layers", uv2=True)
            idx = [0,3,1,0,2,3,4,7,6,4,5,7,0,5,4,0,1,5,2,7,3,2,6,7,0,6,2,0,4,6,1,7,5,1,3,7]
            r.meshes[mi]["primitives"][0]["indices"] = r.b.accessor(idx, "H", "SCALAR", minmax=False)
            r.node(name, mesh=mi, translation=list(at), scale=scale); parts.append((name, role, {}))
        if key in ("fx_f_roles", "fx_f_global") or key in single_of:
            for name, role, at in (("Canvas",14,(0,3,0)),("Banner",17,(0,5,0)),("Rudder",18,(0,1,3)),("Keep",19,(0,2,0)),("Rope",15,(1,3,0))):
                r.node(name,mesh=r.mesh(name,material=ma),translation=list(at),scale=[.05,1,1]);parts.append((name,role,{}))
            r.node("Oars",mesh=oar_bank(r,"Oars",ma,[(0,1,.2,.1,False),(0,-1,.2,.1,False)]));parts.append(("Oars",13,{}))
        recipe(out,key,r.write(models,key),parts,doubleSided=global_double,fixInsideOut=fix,**single_of.get(key,{}))
    # fx_f_alone_single: a hull, a canvas and a rudder with both boxes unticked and nothing else that doubles - the export has no
    # mesh to double at all (no inset is measured, no "made two-sided" line), only the line naming the two left
    r = Rig(); ma = r.material("Paint", (.5, .4, .3))
    r.node("Hull",mesh=r.mesh("Hull",material=ma),translation=[-2,0,-1],scale=[4,1,2])
    r.node("Canvas",mesh=r.mesh("Canvas",material=ma),translation=[0,3,0],scale=[.05,1,1])
    r.node("Rudder",mesh=r.mesh("Rudder",material=ma),translation=[0,1,3],scale=[.05,1,1])
    recipe(out,"fx_f_alone_single",r.write(models,"fx_f_alone_single"),[("Hull",0,{}),("Canvas",14,{}),("Rudder",18,{})],sailSingleSided=True,rudderSingleSided=True)
    # fx_f_twin_* (2026-12-18, the review of the unticked box): a cloth the source models with BOTH sides - a bumpy 7 x 7 sheet of 72
    # triangles and its back. `own`: the back on its own vertices at the front's positions (a weld tier's weld merges them and one of
    # two faces on the same vertices is dropped: the cloth comes out one-sided, and with the box unticked the script must say so);
    # `shared`: the back on the front's own vertices (the import keeps one face of two on the same vertices: nothing for a weld to
    # lose, no line); `gap`: the back 0.05 behind the front (never welded: both sides ship); `material`: the back on its own vertices
    # at the front's positions but on ANOTHER material (the tier welds within a material: faces in one place, none removed, no line).
    def twin_cloth(key, back, role=14, sliver=False, **fields):
        r = Rig(); ma = r.material("Canvas", (.8, .8, .7)); n = 7; pos = []; idx = []
        for j in range(n):
            for i in range(n):
                x, y = i / (n - 1.0), j / (n - 1.0)
                pos.append((2.0 * x - 1.0, 1.0 + 2.0 * y, 0.15 * math.sin(3.0 * x) * math.cos(2.0 * y)))
        for j in range(n - 1):
            for i in range(n - 1):
                a = j * n + i; b = a + 1; c = a + n; d = c + 1
                idx += [a, b, d, a, d, c]
        front = len(pos); tris = [idx[k:k + 3] for k in range(0, len(idx), 3)]
        if back == "own":
            pos += pos[:front]
            for a, b, c in tris: idx += [front + a, front + c, front + b]
        elif back == "shared":
            for a, b, c in tris: idx += [a, c, b]
        elif back == "gap":
            pos += [(px, py, pz - 0.05) for px, py, pz in pos[:front]]
            for a, b, c in tris: idx += [front + a, front + c, front + b]
        r.node("Hull", mesh=r.mesh("Hull", material=ma), translation=[-2, 0, -1], scale=[4, 1, 2])
        if back == "material":
            lining = r.material("Lining", (.3, .3, .5)); bidx = []
            for a, b, c in tris: bidx += [a, c, b]
            front_pos = pos
            if sliver:
                front_pos = pos + [(2, 1, 0), (2.000001, 1, 0), (2, 2, 0)]
                idx += [front, front + 1, front + 2]
            cloth = raw_mesh(r, "Cloth", ma, front_pos, idx)
            r.meshes[cloth]["primitives"].append({"attributes": {"POSITION": r.b.accessor(pos, "f", "VEC3")}, "indices": r.b.accessor(bidx, "H", "SCALAR", minmax=False), "material": lining})
        else:
            cloth = raw_mesh(r, "Cloth", ma, pos, idx)
        r.node("Cloth", mesh=cloth, translation=[0, 0, 0.5])
        recipe(out, key, r.write(models, key), [("Hull", 0, {}), ("Cloth", role, {})], **fields)
    # fx_g_rudder_alone / _single (the window's gate only, sub recipes_gate: no stage job): a hull and a rudder and nothing else. With
    # the Rudder box ticked the doubled mesh is rig work and Generate opens; unticked nothing is asked for and it stays shut.
    for key, fields in (("fx_g_rudder_alone", {}), ("fx_g_rudder_alone_single", {"rudderSingleSided": True})):
        r = Rig(); ma = r.material("Paint", (.5, .4, .3))
        r.node("Hull",mesh=r.mesh("Hull",material=ma),translation=[-2,0,-1],scale=[4,1,2])
        r.node("Rudder",mesh=r.mesh("Rudder",material=ma),translation=[0,1,3],scale=[.05,1,1])
        recipe(out,key,r.write(models,key),[("Hull",0,{}),("Rudder",18,{})],sub="recipes_gate",**fields)
    twin_cloth("fx_f_twin_single", "own", sailReducePct=30.0, sailSingleSided=True)             # the weld drops the back: the WARNING
    twin_cloth("fx_f_twin_single_add", "own", sailReducePct=-50.0, sailSingleSided=True)        # the ADD pass welds too: the WARNING
    twin_cloth("fx_f_twin_single_zero", "own", sailSingleSided=True)                            # the dial at 0: no weld, both sides ship
    twin_cloth("fx_f_twin_ticked", "own", sailReducePct=30.0)                                   # ticked: the doubling gives the back again, no line
    twin_cloth("fx_f_twin_rudder_single", "own", role=18, rudderReducePct=30.0, rudderSingleSided=True)   # the same for a rudder
    twin_cloth("fx_f_twin_shared_single", "shared", sailReducePct=30.0, sailSingleSided=True)   # one face of two survives the import: no line
    twin_cloth("fx_f_twin_gap_single", "gap", sailReducePct=30.0, sailSingleSided=True)         # two skins a gap apart: both ship reduced, no line
    twin_cloth("fx_f_twin_material_single", "material", sailReducePct=30.0, sailSingleSided=True)   # the back on another material: in one place, not welded, no line
    twin_cloth("fx_f_twin_material_single_add", "material", sailReducePct=-50.0, sailSingleSided=True)   # ... but the ADD pass welds every vertex: the WARNING
    twin_cloth("fx_f_twin_material_sliver", "material", sliver=True, sailReducePct=30.0, sailSingleSided=True)
    # The flag is also listed as a sail and sits entirely below the first fold cut. It keeps only SailF3 weights.
    r = Rig(); ma = r.material("Paint", (.5, .4, .3))
    r.node("Hull",mesh=r.mesh("Hull",material=ma),translation=[-2,0,-1],scale=[4,1,2])
    r.node("Canvas",mesh=r.mesh("Canvas",material=ma),translation=[0,5,0],scale=[.05,1,1])
    r.node("Pennant",mesh=r.mesh("Pennant",material=ma),translation=[0,2,0],scale=[.05,.2,.3])
    recipe(out,"fx_f_sail_flag_single",r.write(models,"fx_f_sail_flag_single"),
           [("Hull",0,{}),("Canvas",14,{}),("Pennant",14,{}),("Pennant",17,{})],sailFoldIdle=True,sailSingleSided=True)
    r = Rig(); ma = r.material("Paint", (.5,.4,.3))
    r.node("Hull",mesh=r.mesh("Hull",material=ma),translation=[-5,0,-1],scale=[10,1,2])
    r.node("Rudder",mesh=r.mesh("Rudder",material=ma),translation=[0,0,3],scale=[.1,1,.1])
    recipe(out,"fx_f_bounds",r.write(models,"fx_f_bounds"),[("Hull",0,{}),("Rudder",18,{})],waveEnabled=True,rockDegrees=0,rockPitchDeg=20,rockPitchPhase=0,rockFrames=15)
    r = Rig(); ma = r.material("Paint", (.2,.4,.6))
    r.node("Hull",mesh=r.mesh("Hull",material=ma))
    recipe(out,"fx_f_bright_flat",r.write(models,"fx_f_bright_flat"),[("Hull",0,{})],model1Bright=1.5)
    r = Rig(); ma = r.material("Paint", (.4,.5,.6)); r.node("Hull",mesh=r.mesh("Hull",material=ma)); r.node("Banner",mesh=r.mesh("Banner",material=ma),translation=[0,3,0])
    recipe(out,"fx_f_long_furl",r.write(models,"fx_f_long_furl"),[("Hull",0,{}),("Banner",17,{})],flagFoldOn=True,flagFoldFrames=100,flagFoldDeg=110)
    models_pair = []
    for i, color in enumerate(((180,40,40),(40,180,40))):
        r = Rig(); tx = r.texture(r.image("Albedo",rgb=color)); ma = r.material("Paint",(1,1,1),texture=tx)
        r.node("Hull" if i == 0 else "Deck",mesh=r.mesh("Panel",material=ma,colors=True,uv2=True))
        models_pair.append(r.write(models,"fx_f_texture_source%d"%i))
    recipe(out,"fx_f_merge_textures",models_pair[0],[("Hull",0,{}),("B_Deck",0,{})],srcFile2=models_pair[1],model2Off={"x":3,"y":0,"z":0})
    unnamed = []
    for i, color in enumerate(((180,40,40),(40,180,40))):
        r = Rig(); tx = r.texture(r.image(None,rgb=color)); ma = r.material("Paint",(1,1,1),texture=tx)
        r.node("Hull" if i == 0 else "Deck",mesh=r.mesh("Panel",material=ma))
        unnamed.append(r.write(models,"fx_f_unnamed_source%d"%i))
    recipe(out,"fx_f_merge_unnamed",unnamed[0],[("Hull",0,{}),("B_Deck",0,{})],srcFile2=unnamed[1],model2Off={"x":3,"y":0,"z":0})
    # A join can add UVMap without making any layer active; a BMesh round trip must preserve that.
    r = Rig(); ma = r.material("Paint",(.5,.4,.3))
    r.node("Hull",mesh=r.mesh("Hull",material=ma,uv=False))
    r.node("Panel",mesh=r.mesh("Panel",material=ma),translation=[3,0,0])
    recipe(out,"fx_f_uv_inactive",r.write(models,"fx_f_uv_inactive"),[("Hull",0,{}),("Panel",0,{})],doubleSided=True)
    # From independent probe 042: export samples nonzero Oar_001.x before ending at -0. The yaw lays this hull along Y; the dial
    # (rockAxisChoice 1: X) keeps its oars read along X, as they were when the probe found the sample (2026-12-23: on Auto the oars
    # now follow the hull, another rig - the hull along Y has its own fixtures, fx_r_oars_y*)
    r = Rig(); ma = r.material("Paint",(.5,.4,.3))
    for name, at, scale in (("Hull",[-2,0,-1],[4.131197958073587,2.846877953526476,2.897513393422865]),("Canvas",[0,3,0],[1.260743856890973,3,.05]),("Rudder",[3,1,0],[.1,1,1])):
        r.node(name,mesh=r.mesh(name,material=ma,colors=True),translation=at,scale=scale)
    r.node("Oars",mesh=oar_bank(r,"Oars",ma,[(0,1,.2,.1,False),(0,-1,.2,.1,False)]))
    r.node("Wheel",mesh=r.mesh("Wheel",material=ma,colors=True),translation=[2,.5,1],scale=[.2,1,1])
    recipe(out,"fx_f_signed_zero",r.write(models,"fx_f_signed_zero"),[("Hull",0,{}),("Canvas",14,{}),("Rudder",18,{}),("Oars",13,{}),("Wheel",1,{})],frames=15,wheelReducePct=60,modelRot={"x":0,"y":0,"z":90},sailFoldFrames=1,sailFoldAngleDeg=180,rockAxisChoice=1)



def set_tag(argv, tag, value):
    """The one <tag>=... token (the script takes the FIRST), replaced or appended."""
    for i, t in enumerate(argv):
        if t.startswith(tag + "="):
            argv[i] = tag + "=" + value; return
    argv.append(tag + "=" + value)


EXITS = {
    "fx_fast_missing_placement": (None, lambda a: set_tag(a, "parttx", "@" + a[1] + ".missing")),
    "fx_x_fast_bone": ("EXIT", lambda a: a.__setitem__(4, "NoSuchBone")),
    "fx_x_fast_flip": ("EXIT", lambda a: a.__setitem__(66, "Body")),
    "fx_x_fast_second": ("EXIT", lambda a: a.append("merge2=" + a[1] + "|0,0,0|0,0,0|1")),
    "fx_e2_clamps": (None, lambda a: (a.__setitem__(72, ""), a.__setitem__(73, "nan"), a.__setitem__(75, "inf"))),
    "fx_x_default_names_dir": ("EXIT", lambda a: set_tag(a, "defaultreduce", "@" + os.path.dirname(a[1]).replace("\\", "/") + "|20")),
    "fx_x_shroud_names_dir": ("EXIT", lambda a: set_tag(a, "shroudreduce", "@" + os.path.dirname(a[1]).replace("\\", "/") + "|20")),
    "fx_x_window_names_dir": ("EXIT", lambda a: set_tag(a, "windowreduce", "@" + os.path.dirname(a[1]).replace("\\", "/") + "|20")),
    "fx_d_dial_before_tag_names": ("DIES", lambda a: (a.__setitem__(34, "bad pivot"), set_tag(a, "shroudreduce", "@" + os.path.join(os.path.dirname(a[1]), "names_bad_utf8.txt").replace("\\", "/") + "|20"))),
    "fx_x_tag_before_bad_names": ("EXIT", lambda a: (set_tag(a, "defaultreduce", "nopipe"), set_tag(a, "shroudreduce", "@" + os.path.join(os.path.dirname(a[1]), "names_bad_utf8.txt").replace("\\", "/") + "|20"))),
    "fx_d_pos_names_utf8": ("DIES", lambda a: a.__setitem__(4, "@" + os.path.join(os.path.dirname(a[1]), "names_bad_utf8.txt").replace("\\", "/"))),
    "fx_x_tag_names_utf8": ("EXIT", lambda a: set_tag(a, "shroudreduce", "@" + os.path.join(os.path.dirname(a[1]), "names_bad_utf8.txt").replace("\\", "/") + "|20")),
    # None leaves the job positive: only its argument text is changed after the Lab's builder runs.
    "fx_r_numeric_pct": (None, lambda a: a.__setitem__(54, "0.500000000000000055511151231257827021181583404541015625000000000000000000001")),
    "fx_r_flat_sail": (None, lambda a: set_tag(a, "flagfold", "|")),
    "fx_d_sailfold_overflow": ("DIES", lambda a: a.__setitem__(72, "1e309")),
    "fx_d_unicode_fold": ("DIES", lambda a: (a.__setitem__(72, "\U00011f51"), a.__setitem__(73, "later"))),
    "fx_d_chunk_splice": ("DIES", lambda a: None),
    "fx_r_names_ws": (None, lambda a: a.__setitem__(4, "@" + os.path.join(os.path.dirname(a[1]), "names_ws.txt").replace("\\", "/"))),
    "fx_r_names_bom": ("EXIT", lambda a: a.__setitem__(4, "@" + os.path.join(os.path.dirname(a[1]), "names_bom.txt").replace("\\", "/"))),
    "fx_d_names_empty": ("DIES", lambda a: a.__setitem__(4, "@")),
    "fx_d_names_dir": ("DIES", lambda a: a.__setitem__(4, "@" + os.path.dirname(a[1]).replace("\\", "/"))),
    "fx_d_dial_before_names": ("DIES", lambda a: (a.__setitem__(45, "x"), a.__setitem__(63, "@" + os.path.join(os.path.dirname(a[1]), "absent.txt").replace("\\", "/")))),
    "fx_r_missing_turret": ("EXIT", lambda a: None),
    "fx_r_missing_trail": ("EXIT", lambda a: None),
    "fx_d_trail_frames": ("DIES", lambda a: a.__setitem__(33, "nan")),
    "fx_d_gun_pivot": ("DIES", lambda a: a.__setitem__(34, "x")),
    "fx_d_tracks_along_y": ("DIES", lambda a: None),
    "fx_r_missing_wheel": ("EXIT", lambda a: None),
    "fx_r_missing_rotor": ("EXIT", lambda a: None),
    "fx_e_speeds": (None, lambda a: (a.__setitem__(13, "1.5"), a.__setitem__(14, "0.5"))),
    "fx_e_rockdefault": (None, lambda a: a.__setitem__(18, "")),
    "fx_e_long": (None, lambda a: a.__setitem__(7, "200000")),
    "fx_r_oars_inf": ("DIES", lambda a: a.__setitem__(47, "inf")),
    "fx_r_oars_args": (None, lambda a: (a.__setitem__(47, "nan"), a.__setitem__(58, "nan"), a.__setitem__(59, "inf"))),
    "fx_r_tail_args": (None, lambda a: (a.__setitem__(28, "x"), a.__setitem__(29, "-inf"), a.__setitem__(30, "nan"))),
    "fx_r_orphan": ("EXIT", lambda a: None),
    "fx_r_noscene": ("EXIT", lambda a: None),
    "fx_r_noscene1": ("DIES", lambda a: None),
    "fx_d_sailfold_frames": ("DIES", lambda a: a.__setitem__(72, "x")),
    "fx_d_sailfold_inf": ("DIES", lambda a: a.__setitem__(72, "inf")),
    "fx_d_oar_lift": ("DIES", lambda a: a.__setitem__(56, "1__0")),
    "fx_x_allignored": ("EXIT", lambda a: None),
    "fx_x_bright": ("EXIT", lambda a: set_tag(a, "bright", "1.5|x")),
    "fx_x_flagfold": ("EXIT", lambda a: set_tag(a, "flagfold", "a|b")),
    "fx_x_defaultreduce": ("EXIT", lambda a: set_tag(a, "defaultreduce", "nopipe")),
    "fx_x_shroudreduce": ("EXIT", lambda a: set_tag(a, "shroudreduce", "|abc")),
    "fx_x_gunreduce": ("EXIT", lambda a: set_tag(a, "gunreduce", "abc")),
    "fx_x_turretreduce": ("EXIT", lambda a: set_tag(a, "turretreduce", "inf")),
    "fx_x_turret_quote": ("EXIT", lambda a: set_tag(a, "turretreduce", "can't")),
    "fx_x_turret_space": ("EXIT", lambda a: set_tag(a, "turretreduce", "\u00a0inf")),
    "fx_x_windowreduce": ("EXIT", lambda a: set_tag(a, "windowreduce", "nopipe")),
    "fx_x_railingreduce": ("EXIT", lambda a: set_tag(a, "railingreduce", "|nan")),
    "fx_x_chainreduce": ("EXIT", lambda a: set_tag(a, "chainreduce", "|inf")),
    "fx_x_deckreduce": ("EXIT", lambda a: set_tag(a, "deckreduce", "nopipe")),
    "fx_x_secondariesreduce": ("EXIT", lambda a: set_tag(a, "secondariesreduce", "|abc")),
    "fx_x_caterpillarreduce": ("EXIT", lambda a: set_tag(a, "caterpillarreduce", "nan")),
    "fx_x_merge_missing": ("EXIT", lambda a: set_tag(a, "merge2", "|".join([a[[t.startswith("merge2=") for t in a].index(True)][7:].split("|")[0] + ".missing.glb"] + a[[t.startswith("merge2=") for t in a].index(True)][7:].split("|")[1:]))),
    "fx_d_frames": ("DIES", lambda a: a.__setitem__(7, "15.0")),
    "fx_d_reduce_before_names": ("DIES", lambda a: (a.__setitem__(52, "half"), a.__setitem__(69, a[69] + ".missing.txt"))),
    "fx_d_infinite_count": ("DIES", lambda a: a.__setitem__(12, "inf")),
    "fx_d_nan_count": ("DIES", lambda a: a.__setitem__(22, "nan")),
    "fx_d_flagfold_infinite": ("DIES", lambda a: set_tag(a, "flagfold", "10|inf")),
    "fx_d_merge_offset": ("DIES", lambda a: set_tag(a, "merge2", "|".join([a[[t.startswith("merge2=") for t in a].index(True)][7:].split("|")[0], "a,0,0"] + a[[t.startswith("merge2=") for t in a].index(True)][7:].split("|")[2:]))),
    "fx_d_names": ("DIES", lambda a: a.__setitem__(4, a[4] + ".missing.txt")),
}


# the stage an exit or death fixture stops in, when not stage 1
STAGE_OF = {"fx_d_tracks_along_y": 3, "fx_r_oars_inf": 4, "fx_d_chunk_splice": 2, "fx_r_missing_wheel": 3, "fx_r_missing_rotor": 3, "fx_r_missing_turret": 3, "fx_r_missing_trail": 3, "fx_r_names_bom": 3}


def exits(jobs_path):
    n = 0
    for line in open(jobs_path, encoding="utf-8").read().split("\n"):
        if not (line.startswith("JOB\t") or line.startswith("FAST\t")):
            continue
        f = line.rstrip("\r").split("\t"); key = f[1]; argv = f[2:]
        if key not in EXITS:
            raise SystemExit("an exit recipe %s has no edit in EXITS" % key)
        kind, edit = EXITS[key]; edit(argv); n += 1
        stage = STAGE_OF.get(key, 1)
        print("\t".join([f[0], key if kind is None else "%s:%d:%s" % (kind, stage, key)] + argv))   # a FAST line stays one: the fast path's refusals
        if key == "fx_d_frames":
            # The same frames argument on a skinned, animated FBX (the anim_bones fixture). The reader leaves such a
            # vehicle .fbx by name (ReadForVehicle), and so does production: Blender imports it and dies at int(argv[7])
            # AFTER the import (vehicle_rig.py ~line 1081; only int(inf) of a flag-fold count is pre-import, PreDie). So
            # the job's verdict is the named leave with Blender's death recorded (DIES:1), not an argument failure
            # compared before the import - the review's first wording, corrected 2026-11-02 from the drill's verdict row.
            sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "fbx-drill"))
            from fbx_animation_fixtures import fixtures as fbx_fixtures
            from fbx_fixtures import write_fbx
            source = os.path.join(os.path.dirname(argv[1]), "fx_d_fbx_before_import.fbx")
            for name, nodes, version in fbx_fixtures():
                if name == "anim_bones":
                    write_fbx(source, version, nodes); break
            fbx_argv = list(argv); fbx_argv[1] = source.replace("\\", "/")
            print("\t".join(["JOB", "DIES:1:fx_d_fbx_before_import"] + fbx_argv))
    if n != len(EXITS):
        raise SystemExit("expected %d exit jobs, got %d" % (len(EXITS), n))


if __name__ == "__main__":
    if sys.argv[1] == "--exits":
        exits(sys.argv[2])
    else:
        main(sys.argv[1])
