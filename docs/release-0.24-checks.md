# StoryCanvas 0.24 Windows checks; native acceptance pending

All 1684 checks passed across 32 suites on Windows/.NET10.0.404. The final published App/Core match the hash-bearing reports and each test deployment. Current evidence is the validation-index-v024.json and release-v024 logs. Historical report suffixes remain for provenance. The tested0.23 primary remains unchanged until fresh native state acceptance and live editor review pass.

Windows validation fixed a state-list validator that confused descendant labels with direct list text. The malformed-source test builder now uses preserving input copies, and WPF checks track the original seed and rich inline text correctly. State selection/order/preview/text/style/direct-RGB-fill scenarios, 32 original projects, source preservation, Undo, Windows locks and prior authoring workflows pass.

Core SHA256: `05AADFABAF18FEF5BB2F9A12FB2BD77D2E144224D077E401BD595E6CBAAE9978`

App SHA256: `EFDC336228034284370F8904EB4306CDD5E5D30D9D8D3437FC1EB382F70065AE`

| Suite | Passed |
| --- | ---: |
| ClipboardImageChecks | 45 |
| CourseOrganizationChecks | 53 |
| CourseStructureChecks | 48 |
| GroupChecks | 42 |
| InitialStateChecks | 46 |
| LayerCreationChecks | 60 |
| ObjectArrangementChecks | 41 |
| ObjectClipboardChecks | 45 |
| ObjectCreationChecks | 41 |
| ObjectStructureChecks | 45 |
| PackageHistoryChecks | 48 |
| PackagePartChecks | 10 |
| PackageWriterChecks | 800 |
| PortableClipboardChecks | 18 |
| PortableImageResourceChecks | 55 |
| ProjectCreationChecks | 11 |
| SaveReliabilityChecks | 9 |
| SlideCreationChecks | 48 |
| StoryCanvas.ArrangementChecks | 28 |
| StoryCanvas.AuthoringChecks | 8 |
| StoryCanvas.CourseOrganizationChecks | 8 |
| StoryCanvas.CourseStructureChecks | 6 |
| StoryCanvas.CreationChecks | 7 |
| StoryCanvas.DesktopChecks | 24 |
| StoryCanvas.FlowChecks | 18 |
| StoryCanvas.ImageResourceChecks | 15 |
| StoryCanvas.InitialStateChecks | 6 |
| StoryCanvas.LayerCreationChecks | 26 |
| StoryCanvas.NewProjectChecks | 9 |
| StoryCanvas.SlideCreationChecks | 9 |
| StoryCanvas.SlideTabChecks | 11 |
| TextAuthoringChecks | 44 |
