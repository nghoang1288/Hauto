Python-like workflow DSL

Supported blocks:

```python
loop:
    scan:
        click("skip", region=auto, wait=2)
    wait(1)
```

Commands:

- `click("image", region=auto, wait=1)`
- `until_click("image", region=auto, miss_tap=(642, 605), miss_wait=1, wait=2)`
- `tap(985, 618, wait=2)`
- `wait(1)`
- `status("Starting...")`
- `if exists("image", region=auto):`
- `break`

Regions:

- `auto`: use `Images/{image}.meta.json` crop metadata.
- `full`: search the full screenshot.
- `(x1, y1, x2, y2)`: search a custom rectangle.
