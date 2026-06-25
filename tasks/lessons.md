# Lessons

- Keep Evanesco one-purpose: one dropped item, one action, one output panel.
- Never require ExifTool installation, PATH changes, admin rights, or Windows-folder placement.
- Keep project, dependencies, build outputs, and reports on D:.
- Never delete files; move unwanted artifacts to `D:\fordeletion`.
- Never make a distributed portable build depend on this development computer's `D:` drive. Target computers use their writable Windows temp location; local tests override runtime paths to D:.
- MP4/MOV QuickTime date atoms are mandatory and `-all=` alone leaves real video dates behind. Include explicit blank QuickTime/Track/Media date assignments and video regression tests.
