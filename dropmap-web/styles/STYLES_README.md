# CSS – TIEDOSTO → SISÄLTÖ

## globals.css
- VAIN `@import`
- EI tyylejä

---

## core/reset.css
- reset / normalize

## core/base.css
- body
- html
- p, a, ul, ol
- yleiset elementit

## core/typography.css
- h1–h6
- perus tekstikoot
- line-height

## core/accessibility.css
- :focus
- prefers-reduced-motion
- .sr-only

## core/media.css
- breakpoint-helperit
- media query -säännöt

---

## tokens/colors.css
- KAIKKI väriarvot
- --color-bg-*
- --color-text-*
- --color-border-*

## tokens/spacing.css
- KAIKKI padding / margin / gap -arvot
- --space-*

## tokens/radius.css
- KAIKKI border-radius -arvot
- --radius-*

## tokens/typography.css
- font familyt
- font size -arvot
- text-scale muuttujat

## tokens/shadows.css
- shadow-arvot
- glow-arvot

## tokens/z-index.css
- z-index tasot

## tokens/motion.css
- animation durationit
- easing-arvot

---

## themes/light.css
- vaalean teeman värien override
- EI muuta

## themes/dark.css
- tumman teeman värien override
- EI muuta

---

## layout/shell.css
- header / main / footer spacing

## layout/grid.css
- sivun gridit
- päälayout

## layout/containers.css
- max-width
- sivun paddingit

## layout/regions.css
- header
- main
- footer (rakenne, ei design)

---

## components/header.css
- headerin ulkonäkö

## components/footer.css
- footerin ulkonäkö

## components/navigation.css
- navigaation tyyli

## components/buttons.css
- napit
- hover / active

## components/links.css
- linkkien tyyli

## components/forms.css
- inputit
- labelit
- textarea

## components/typography.css
- tekstikomponentit

---

## utilities/spacing.css
- .mt-*
- .mb-*
- .gap-*

## utilities/display.css
- .flex
- .grid
- .hidden

## utilities/text.css
- .text-center
- .uppercase

## utilities/visually-hidden.css
- .visually-hidden

## utilities/state.css
- .is-active
- .is-disabled

---

## states/loading.css
- loading-UI

## states/empty.css
- empty-state UI

## states/error.css
- error-state UI

---

## vendor/normalize.css
- ulkopuolinen CSS
- EI muokata suoraan
