The Vehicle Lab's direct FBX import held to Blender in the unit suite (Tests/VehicleFbxDirectGoldenTests.cs).

two_parts.fbx is generated test geometry (two triangulated cubes, per-corner UVs, the second turned by an XYZ Euler
rotation), written by:

    python tools/fbx-drill/fbx_vehicle_fixtures.py tools/fbx-drill Tests/Fixtures/fbx_vehicle

two_parts_Spin.blender.glb is Blender's own output for it, the golden: Blender 5.1.2, editor/Tools~/vehicle_rig.py at
master 9945258c, 2026-12-10, argv after `--`: `rig <two_parts.fbx> <out.glb>`, then argv[3..5] empty, `AUTO` `15` `-360`,
and 67 empty arguments (76 in all; the test's argv). In Git Bash:

    args=(); for i in $(seq 0 75); do args+=(""); done
    args[0]=rig; args[1]=Tests/Fixtures/fbx_vehicle/two_parts.fbx; args[2]=Tests/Fixtures/fbx_vehicle/two_parts_Spin.blender.glb
    args[6]=AUTO; args[7]=15; args[8]=-360
    blender --background --python editor/Tools~/vehicle_rig.py -- "${args[@]}"

When vehicle_rig.py's output changes on purpose, make the golden again this way: the C# port must then match the new one.
