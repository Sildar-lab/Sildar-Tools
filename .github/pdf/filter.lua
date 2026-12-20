-- Pandoc filter for the guide PDFs.
-- 1. Turns GitHub alert boxes ("> [!NOTE]", "> [!TIP]", "> [!WARNING]") into styled boxes.
-- 2. Points links to other pages at the same page on GitHub, because a PDF cannot open a .md file.
-- The GitHub address and the tag come from the metadata fields repo_url and ref.

local repo_url = "https://github.com/Sildar-lab/Sildar-Tools"
local ref = "main"

local titles = { NOTE = "Note", TIP = "Tip", IMPORTANT = "Important", WARNING = "Warning", CAUTION = "Caution" }
local icons = { NOTE = "notebook-pen", TIP = "lightbulb", IMPORTANT = "notebook-pen", WARNING = "shield-alert", CAUTION = "shield-alert" }

function Meta(meta)
  if meta.repo_url then repo_url = pandoc.utils.stringify(meta.repo_url) end
  if meta.ref then ref = pandoc.utils.stringify(meta.ref) end
end

-- The styled box: icon and bold title on the first line, then the box's own blocks.
function alert_box(kind, body)
  local icon = pandoc.Image({}, "images/icons/" .. icons[kind] .. ".svg", "", pandoc.Attr("", { "alert-icon" }))
  local blocks = { pandoc.Para({ icon, pandoc.Space(), pandoc.Strong({ pandoc.Str(titles[kind]) }) }) }
  for _, b in ipairs(body) do blocks[#blocks + 1] = b end
  return pandoc.Div(blocks, pandoc.Attr("", { "alert", "alert-" .. kind:lower() }))
end

function BlockQuote(el)
  local first = el.content[1]
  if not first or first.t ~= "Para" or not first.content[1] or first.content[1].t ~= "Str" then return nil end
  local kind = first.content[1].text:match("^%[!(%u+)%]$")
  if not kind or not titles[kind] then return nil end
  -- Drop the marker and the line break after it.
  local rest = {}
  for i = 2, #first.content do rest[#rest + 1] = first.content[i] end
  while #rest > 0 and (rest[1].t == "SoftBreak" or rest[1].t == "LineBreak" or rest[1].t == "Space") do
    table.remove(rest, 1)
  end
  local body = {}
  if #rest > 0 then body[#body + 1] = pandoc.Para(rest) end
  for i = 2, #el.content do body[#body + 1] = el.content[i] end
  return alert_box(kind, body)
end

-- Newer pandoc (3.1.11 and later, as on the GitHub runner) reads "> [!NOTE]" itself, as a Div with the class "note"
-- and a first Div with the class "title" ("Note"), so BlockQuote above never sees it: st-0.1.1 PDFs showed a plain
-- "Note" line with no box. This handles that form the same way. Pandoc 3.1.3 (no alerts) still goes through BlockQuote.
function Div(el)
  local kind
  for _, c in ipairs(el.classes) do
    if titles[c:upper()] and c == c:lower() then kind = c:upper() end
  end
  if not kind then return nil end
  local body = {}
  for _, b in ipairs(el.content) do
    if not (b.t == "Div" and b.classes:includes("title")) then body[#body + 1] = b end
  end
  return alert_box(kind, body)
end

local function rewrite(target)
  if target:match("^%a+:") or target:match("^#") then return target end
  local path, anchor = target:match("^([^#]*)(#?.*)$")
  if path:match("^%.%./") then
    local rest = path:sub(4)
    if rest == "README.md" or rest == "" then return repo_url .. anchor end
    return repo_url .. "/blob/" .. ref .. "/" .. rest .. anchor
  end
  return repo_url .. "/blob/" .. ref .. "/docs/" .. path .. anchor
end

function Link(el)
  el.target = rewrite(el.target)
  return el
end

-- Keeps a heading together with what follows it, up to and including its picture and the
-- numbered list under the picture, so a heading never sits alone at the bottom of a page.
local function has_image(b)
  local found = false
  pandoc.walk_block(b, { Image = function(i)
    if not i.src:match("%.svg$") then found = true end
    return i
  end })
  return found
end

local function is_marks(b)
  return b and b.t == "RawBlock" and b.text:match("<!%-%- marks %-%->") ~= nil
end

local function is_anchor(b)
  if b.t == "RawBlock" then return true end
  if b.t ~= "Para" then return false end
  for _, x in ipairs(b.content) do
    if x.t ~= "RawInline" and x.t ~= "Space" and x.t ~= "SoftBreak" then return false end
  end
  return true
end

local function keep_together(blocks)
  local out = {}
  local pending = {}
  local i = 1
  local n = #blocks
  local function emit(div)
    if #pending > 0 then
      for k = #pending, 1, -1 do table.insert(div.content, 1, pending[k]) end
      pending = {}
    end
    out[#out + 1] = div
  end
  while i <= n do
    local b = blocks[i]
    if b.t == "Header" and b.level == 1 and i > 1 then
      -- a part title (How to, Every tab) goes with the first section after it
      pending[#pending + 1] = b
      i = i + 1
      while i <= n and is_anchor(blocks[i]) do pending[#pending + 1] = blocks[i]; i = i + 1 end
    elseif b.t == "Header" and b.level >= 2 then
      -- look ahead for a picture before the next heading
      local last = i + 1
      local img_at = nil
      local j = i + 1
      while j <= n and j <= i + 5 and blocks[j].t ~= "Header" do
        if has_image(blocks[j]) then img_at = j break end
        j = j + 1
      end
      if img_at then
        last = img_at
        if is_marks(blocks[last + 1]) and blocks[last + 2] and blocks[last + 2].t == "OrderedList" then
          last = last + 2
        end
      end
      if last > n or (blocks[last] and blocks[last].t == "Header") then last = i end
      local group = {}
      for k = i, last do group[#group + 1] = blocks[k] end
      emit(pandoc.Div(group, pandoc.Attr("", { "keep" })))
      i = last + 1
    elseif has_image(b) and is_marks(blocks[i + 1]) and blocks[i + 2] and blocks[i + 2].t == "OrderedList" then
      out[#out + 1] = pandoc.Div({ b, blocks[i + 1], blocks[i + 2] }, pandoc.Attr("", { "keep" }))
      i = i + 3
    else
      for k = 1, #pending do out[#out + 1] = pending[k] end
      pending = {}
      out[#out + 1] = b
      i = i + 1
    end
  end
  for k = 1, #pending do out[#out + 1] = pending[k] end
  return out
end

function Pandoc(doc)
  doc.blocks = keep_together(doc.blocks)
  return doc
end

return { { Meta = Meta }, { BlockQuote = BlockQuote, Div = Div, Link = Link }, { Pandoc = Pandoc } }
