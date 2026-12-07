# Walter CMS

Walter is a dark-mode CMS built with C# and Blazor on .NET 10. It stores pages and their ordered content blocks in a local JSON file.

## Run locally

From the repository root, use the .NET 10 SDK:

```sh
dotnet run --urls http://localhost:5000
```

Open [the public site](http://localhost:5000/) or [the admin](http://localhost:5000/walter). The local default username and password are both `walter`. Set `Admin__Username` and `Admin__Password` and serve over HTTPS before exposing the app publicly.

Publish a page to make it public. The slug `home` maps to the root URL. Other slugs map to `/<slug>`. Published pages with **Show in navigation** enabled appear in ascending menu position. Use **Move up** and **Move down** to control the order of the content blocks.

## Add a template

Create `templates/<template-name>/index.html`. Use a lowercase name with letters, digits and hyphens, then select that template in the page editor. The `studio` and `journal` templates show two complete examples.

| Placeholder | Output |
| --- | --- |
| `{{title}}` | The escaped page title |
| `{{navigation}}` | Links to published pages included in the menu |
| `{{blocks}}` | The page's content blocks in editor order |

An optional `block.html` in the same folder can use `{{heading}}` and `{{content}}`. These expand to an escaped heading and an escaped paragraph, respectively, and are omitted when blank. Place template HTML in the template folder and any shared CSS, scripts or images in `wwwroot`. Reference those public assets with root-relative URLs.

## Data

The app creates `data/pages.json` with a starter page on first use. To persist content elsewhere, set `Cms__DataFile`. Run one application process per data file. Back up this file alongside your templates.

ASP.NET Core manages sign-in and antiforgery keys. If the host needs an explicit key location, set `Cms__KeysDirectory` to a private, writable directory outside the web root.
