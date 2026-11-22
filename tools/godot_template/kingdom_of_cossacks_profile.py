# SCons option profile for kingdom_of_cossacks export templates (Godot 4.7.2-stable, .NET).  C#-SAFE VERSION.
# Usage (Android, as built for the shipped template):
#   у вихідному коді Godot спершу: git apply <проєкт>/tools/godot_template/vma_block_size.patch
#   (блоки відеопам'яті VMA по 64 МБ замість 256 — __docs/developer-guide/android.md, «Патч блоків відеопам'яті»)
#   scons platform=android target=template_release arch=arm64 profile=<this file> \
#         build_profile=<kingdom_of_cossacks.gdbuild> lto=full linkflags="-Wl,--pack-dyn-relocs=android"
#   then: cd platform/android/java && gradlew generateGodotMonoTemplates
# (--pack-dyn-relocs=android needs Android API 23+; the game's minSdk is 24. Not for other platforms.)
#
# RULE (C#): GodotSharp.dll resolves EVERY method bind of a class in its static constructor and
# throws NativeMethodBindNotFoundException if one is missing. So nothing here may remove a method
# from a class that stays registered. That rules out the engine-wide switches disable_physics_2d/3d,
# disable_navigation_2d/3d, disable_xr and disable_3d/disable_advanced_gui: they #ifdef out binds in
# Viewport, World3D, Skeleton3D, Mesh, Camera3D, RenderingServer... (the first phone test broke on
# Viewport.set_physics_object_picking). Module removals below were checked: no bind in core/scene/
# servers/main/drivers/platform/kept modules is inside #ifdef MODULE_<dropped>_ENABLED
# (audit_binds.py). Physics/navigation/XR are dropped as MODULES only: their node and server classes
# stay registered with all methods, and the engine falls back to the always-registered Dummy
# physics/navigation servers.
production = "yes"
optimize = "size"
debug_symbols = "no"
module_mono_enabled = "yes"

graphite = "no"                # SIL Graphite shaping inside HarfBuzz only; fonts are OpenType
# brotli stays ON: the engine's built-in fallback font (default theme) is embedded as WOFF2.

# Modules off (whole modules/classes only).
module_astcenc_enabled = "no"         # no ASTC textures (ETC2 on mobile, S3TC on PC)
module_basis_universal_enabled = "no" # no Basis/KTX2 textures
module_bcdec_enabled = "no"           # BC decompression; not used on Android
module_bmp_enabled = "no"             # runtime image loaders: all images are imported .ctex
module_dds_enabled = "no"
module_hdr_enabled = "no"
module_jpg_enabled = "no"
module_ktx_enabled = "no"
module_tga_enabled = "no"
module_tinyexr_enabled = "no"
module_camera_enabled = "no"          # CameraServer/CameraFeed classes stay (servers), only drivers go
module_csg_enabled = "no"
module_gridmap_enabled = "no"
module_fbx_enabled = "no"             # runtime FBX/glTF loading; models are imported scenes
module_gltf_enabled = "no"
module_gdscript_enabled = "no"        # C# game; .gd files are editor-only import scripts
module_jsonrpc_enabled = "no"
module_interactive_music_enabled = "no"
module_mp3_enabled = "no"             # audio is synthesized at runtime (AudioStreamWAV)
module_ogg_enabled = "no"
module_vorbis_enabled = "no"
module_theora_enabled = "no"
module_mbedtls_enabled = "no"         # no TLS/DTLS/Crypto; Crypto/TLS classes stay (no implementation)
module_msdfgen_enabled = "no"         # no MSDF fonts
module_raycast_enabled = "no"         # occlusion culling not enabled
module_regex_enabled = "no"           # C# uses .NET types; RichTextLabel only uses RegEx for custom-effect tag args
module_text_server_fb_enabled = "no"  # off by default anyway; text_server_adv is kept and used
module_upnp_enabled = "no"
module_visual_shader_enabled = "no"   # only .gdshader text shaders
module_webrtc_enabled = "no"
module_websocket_enabled = "no"
module_zip_enabled = "no"             # ZIPReader/ZIPPacker classes (core minizip stays)
# Physics / navigation / XR implementations (nodes + servers stay; Dummy servers are used).
module_godot_physics_2d_enabled = "no"
module_godot_physics_3d_enabled = "no"
module_jolt_physics_enabled = "no"
module_vhacd_enabled = "no"
module_navigation_2d_enabled = "no"   # paths use core AStarGrid2D
module_navigation_3d_enabled = "no"
module_openxr_enabled = "no"
module_mobile_vr_enabled = "no"
module_webxr_enabled = "no"

# Kept: enet, multiplayer, noise, freetype, text_server_adv, svg (default theme icons),
# webp (lossless .ctex), etcpak (ETC decompression fallback), meshoptimizer (runtime
# ImporterMesh.GenerateLods), glslang (Vulkan shaders), mono. Editor-only/debug-only
# modules are already excluded from release templates.
