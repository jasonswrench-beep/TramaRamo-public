# How a new course is made (no bundled template since round 82)

Since round 82 (2026-12-05) TramaRamo writes every part of a new course itself, in `src/TramaRamo.Core/StoryNewCourseParts.cs`. The Core embeds no course template, and a new course contains no image, thumbnail, player-settings or feature-manifest part.

What a new course holds:

- One scene with one empty slide (the existing blank-slide factory), plus the format's default question bank.
- One Content master named "TramaRamo" with two empty layouts ("Blank", and "Blank, cream background" so Apply Layout has a choice), and one Feedback master named "TramaRamo Feedback" with one empty "Blank" layout. Their colour scheme is TramaRamo's palette (forest #2F3B33, cream #F2EFE6, sand #D9C9A8, sage #A3B5A0, moss #5E7A62) and their font is Arial.
- A theme named "TramaRamo", empty view properties and default styles, `docProps/app.xml` naming TramaRamo, a summary without thumbnails, and core properties with the author and title the user entered.

What follows the .story format rather than any course: element and attribute names, the "nothing set" default values, and the fixed identifiers the format uses for built-in records (the shared master/layout `layoutG`, and the ids of the three built-in player variables). Every other identifier is a new random GUID.

## Before round 82

Until round 81 a new course was copied from `Resources/BlankCourse.template.zip`, an empty course that Storyline 3.20 had saved in an earlier development session. Its identifiers were regenerated and its first slide replaced, but it kept Storyline's own masters and layouts (Clean, Classic and Modern, 17 layouts), its player settings, a thumbnail and a slide image. Jason decided on 2026-12-05 that TramaRamo should ship none of that, so round 82 removed the file. Release notes up to 0.24 still mention it.

Storyline acceptance of a round 82 course (open, add a slide, Save As) is a separate check, run only when Jason is away from the machine.
