use std::collections::{HashMap, HashSet};
use std::fs::{self, File};
use std::io::{Cursor, Read, Write};
use std::path::Path;

use quick_xml::events::{BytesStart, Event};
use quick_xml::{Reader, Writer};
use zip::write::SimpleFileOptions;
use zip::{CompressionMethod, DateTime, ZipArchive, ZipWriter};

use crate::models::{DocumentOptions, Finding, FindingAction, MetadataCategory, MetadataField};

pub const OOXML_EXTENSIONS: &[&str] = &[
    "docx", "docm", "dotx", "dotm", "xlsx", "xlsm", "xltx", "xltm", "pptx", "pptm", "potx",
    "potm", "ppsx", "ppsm",
];

pub const ODF_EXTENSIONS: &[&str] = &["odt", "ods", "odp", "odg", "odf", "ott", "ots", "otp"];

pub const CORE_PART: &str = "docProps/core.xml";
pub const APP_PART: &str = "docProps/app.xml";
pub const CUSTOM_PART: &str = "docProps/custom.xml";
pub const ODF_META_PART: &str = "meta.xml";

const EMPTY_CORE: &str = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n\
<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" \
xmlns:dc=\"http://purl.org/dc/elements/1.1/\" \
xmlns:dcterms=\"http://purl.org/dc/terms/\" \
xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" \
xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" />";

const EMPTY_APP: &str = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n\
<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\" \
xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\" />";

const EMPTY_CUSTOM: &str = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n\
<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" \
xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\" />";

const EMPTY_ODF_META: &str = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n\
<office:document-meta xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" office:version=\"1.2\">\
<office:meta /></office:document-meta>";

const COMMENT_PARTS: &[&str] = &[
    "word/comments.xml",
    "word/commentsExtended.xml",
    "word/commentsIds.xml",
    "word/commentsExtensible.xml",
];

const CHANGE_RECORD_LOCALS: &[&str] = &[
    "rPrChange",
    "pPrChange",
    "tblPrChange",
    "tblPrExChange",
    "tcPrChange",
    "trPrChange",
    "sectPrChange",
    "tblGridChange",
    "cellIns",
    "cellDel",
    "cellMerge",
    "customXmlInsRangeStart",
    "customXmlInsRangeEnd",
    "customXmlDelRangeStart",
    "customXmlDelRangeEnd",
    "moveFromRangeStart",
    "moveFromRangeEnd",
    "moveToRangeStart",
    "moveToRangeEnd",
];

const INTERESTING_PROPS: &[&str] = &[
    "creator",
    "lastModifiedBy",
    "lastPrinted",
    "revision",
    "Company",
    "Manager",
    "Template",
    "Application",
    "TotalTime",
    "initial-creator",
    "creation-date",
    "editing-cycles",
    "editing-duration",
    "generator",
    "title",
    "subject",
    "description",
    "keywords",
];

pub fn all_office_extensions() -> Vec<&'static str> {
    let mut out = Vec::with_capacity(OOXML_EXTENSIONS.len() + ODF_EXTENSIONS.len());
    out.extend_from_slice(OOXML_EXTENSIONS);
    out.extend_from_slice(ODF_EXTENSIONS);
    out
}

pub fn is_ooxml_file(path: &Path) -> bool {
    has_ext(path, OOXML_EXTENSIONS)
}

pub fn is_odf_file(path: &Path) -> bool {
    has_ext(path, ODF_EXTENSIONS)
}

pub fn is_office_file(path: &Path) -> bool {
    is_ooxml_file(path) || is_odf_file(path)
}

fn has_ext(path: &Path, exts: &[&str]) -> bool {
    let Some(ext) = path.extension().and_then(|e| e.to_str()) else {
        return false;
    };
    let lower = ext.to_ascii_lowercase();
    exts.iter().any(|&c| c == lower)
}

pub fn replacement_for(entry_name: &str, odf: bool) -> Option<&'static str> {
    if odf {
        return (entry_name == ODF_META_PART).then_some(EMPTY_ODF_META);
    }
    match entry_name {
        CORE_PART => Some(EMPTY_CORE),
        APP_PART => Some(EMPTY_APP),
        CUSTOM_PART => Some(EMPTY_CUSTOM),
        _ => None,
    }
}

fn local_name(bytes: &[u8]) -> &str {
    let s = std::str::from_utf8(bytes).unwrap_or("");
    match s.rsplit_once(':') {
        Some((_, local)) => local,
        None => s,
    }
}

fn strip_bom(bytes: &[u8]) -> &[u8] {
    if bytes.starts_with(&[0xEF, 0xBB, 0xBF]) {
        &bytes[3..]
    } else {
        bytes
    }
}

/// Extracts `(property_name, value)` pairs from OOXML `docProps/*.xml` or ODF `meta.xml`.
pub fn describe_properties(xml: &str) -> Vec<(String, String)> {
    let mut out = Vec::new();
    let mut reader = Reader::from_str(xml);
    reader.config_mut().trim_text(true);
    let mut current_tag: Option<String> = None;
    let mut buf = Vec::new();

    loop {
        match reader.read_event_into(&mut buf) {
            Ok(Event::Start(ref e)) => {
                let name = local_name(e.name().as_ref()).to_string();
                if INTERESTING_PROPS
                    .iter()
                    .any(|&k| k.eq_ignore_ascii_case(&name))
                {
                    current_tag = Some(name);
                } else {
                    current_tag = None;
                }
            }
            Ok(Event::Text(ref t)) => {
                if let Some(ref tag) = current_tag {
                    let val = t.unescape().map(|s| s.trim().to_string()).unwrap_or_default();
                    if !val.is_empty() {
                        out.push((tag.clone(), val));
                    }
                }
            }
            Ok(Event::End(_)) => {
                current_tag = None;
            }
            Ok(Event::Eof) | Err(_) => break,
            _ => {}
        }
        buf.clear();
    }
    out
}

pub struct OfficePackage {
    order: Vec<String>,
    entries: HashMap<String, Vec<u8>>,
}

impl OfficePackage {
    pub fn load(path: &Path) -> Result<Self, String> {
        let file = File::open(path).map_err(|e| e.to_string())?;
        let mut archive = ZipArchive::new(file).map_err(|e| format!("Not a readable Office package: {e}"))?;
        let mut order = Vec::new();
        let mut entries = HashMap::new();

        for i in 0..archive.len() {
            let mut entry = archive.by_index(i).map_err(|e| e.to_string())?;
            if entry.is_dir() {
                continue;
            }
            let name = entry.name().to_string();
            let mut data = Vec::new();
            entry.read_to_end(&mut data).map_err(|e| e.to_string())?;
            if !entries.contains_key(&name) {
                order.push(name.clone());
            }
            entries.insert(name, data);
        }

        Ok(Self { order, entries })
    }

    pub fn save(&self, path: &Path) -> Result<(), String> {
        let file = File::create(path).map_err(|e| e.to_string())?;
        let mut zip = ZipWriter::new(file);
        // Fixed naive MS-DOS timestamp 2000-01-01 00:00:00 (identical across timezones).
        let neutral = DateTime::from_date_and_time(2000, 1, 1, 0, 0, 0)
            .map_err(|e| format!("Invalid neutral zip datetime: {e:?}"))?;
        let opts = SimpleFileOptions::default()
            .compression_method(CompressionMethod::Deflated)
            .last_modified_time(neutral);

        for name in &self.order {
            if let Some(bytes) = self.entries.get(name) {
                zip.start_file(name, opts).map_err(|e| e.to_string())?;
                zip.write_all(bytes).map_err(|e| e.to_string())?;
            }
        }
        zip.finish().map_err(|e| e.to_string())?;
        Ok(())
    }

    pub fn names(&self) -> Vec<String> {
        self.order.clone()
    }

    pub fn contains(&self, name: &str) -> bool {
        self.entries.contains_key(name)
    }

    pub fn read_text(&self, name: &str) -> Option<String> {
        let bytes = self.entries.get(name)?;
        Some(String::from_utf8_lossy(strip_bom(bytes)).to_string())
    }

    pub fn write_text(&mut self, name: &str, text: &str) {
        if !self.entries.contains_key(name) {
            self.order.push(name.to_string());
        }
        self.entries.insert(name.to_string(), text.as_bytes().to_vec());
    }

    pub fn remove(&mut self, name: &str) -> bool {
        if self.entries.remove(name).is_some() {
            self.order.retain(|n| n != name);
            true
        } else {
            false
        }
    }

    pub fn rels_path_for(part_name: &str) -> String {
        match part_name.rfind('/') {
            Some(slash) => format!("{}_rels/{}.rels", &part_name[..=slash], &part_name[slash + 1..]),
            None => format!("_rels/{part_name}.rels"),
        }
    }

    pub fn resolve_target(owner_part: &str, target: &str) -> Option<String> {
        if target.is_empty() {
            return None;
        }
        if let Some(abs) = target.strip_prefix('/') {
            return Some(abs.to_string());
        }
        let dir = match owner_part.rfind('/') {
            Some(slash) => &owner_part[..=slash],
            None => "",
        };
        let combined = format!("{dir}{target}");
        let mut parts: Vec<&str> = Vec::new();
        for seg in combined.split('/') {
            if seg.is_empty() || seg == "." {
                continue;
            }
            if seg == ".." {
                parts.pop();
            } else {
                parts.push(seg);
            }
        }
        Some(parts.join("/"))
    }

    pub fn remove_relationships_to(&mut self, owner_part: &str, removed_parts: &[String]) -> Vec<String> {
        let rels_path = Self::rels_path_for(owner_part);
        let Some(xml) = self.read_text(&rels_path) else {
            return Vec::new();
        };

        let removed_lower: HashSet<String> =
            removed_parts.iter().map(|s| s.to_ascii_lowercase()).collect();
        let mut dropped_ids = Vec::new();
        let mut changed = false;

        let mut reader = Reader::from_str(&xml);
        let mut writer = Writer::new(Cursor::new(Vec::new()));
        let mut buf = Vec::new();
        let mut skip_depth: usize = 0;

        loop {
            match reader.read_event_into(&mut buf) {
                Ok(Event::Start(ref e)) => {
                    if skip_depth > 0 {
                        skip_depth += 1;
                    } else if local_name(e.name().as_ref()) == "Relationship"
                        && rel_matches(e, owner_part, &removed_lower, &mut dropped_ids)
                    {
                        changed = true;
                        skip_depth = 1;
                    } else {
                        let _ = writer.write_event(Event::Start(e.clone()));
                    }
                }
                Ok(Event::Empty(ref e)) => {
                    if skip_depth == 0 {
                        if local_name(e.name().as_ref()) == "Relationship"
                            && rel_matches(e, owner_part, &removed_lower, &mut dropped_ids)
                        {
                            changed = true;
                        } else {
                            let _ = writer.write_event(Event::Empty(e.clone()));
                        }
                    }
                }
                Ok(Event::End(ref e)) => {
                    if skip_depth > 0 {
                        skip_depth -= 1;
                    } else {
                        let _ = writer.write_event(Event::End(e.clone()));
                    }
                }
                Ok(Event::Eof) => break,
                Ok(ev) => {
                    if skip_depth == 0 {
                        let _ = writer.write_event(ev);
                    }
                }
                Err(_) => return dropped_ids,
            }
            buf.clear();
        }

        if changed {
            if let Ok(out) = String::from_utf8(writer.into_inner().into_inner()) {
                self.write_text(&rels_path, &out);
            }
        }
        dropped_ids
    }

    pub fn remove_content_type_overrides(&mut self, removed_parts: &[String]) {
        let Some(xml) = self.read_text("[Content_Types].xml") else {
            return;
        };
        let removed_lower: HashSet<String> =
            removed_parts.iter().map(|s| s.to_ascii_lowercase()).collect();
        let mut changed = false;

        let mut reader = Reader::from_str(&xml);
        let mut writer = Writer::new(Cursor::new(Vec::new()));
        let mut buf = Vec::new();
        let mut skip_depth: usize = 0;

        loop {
            match reader.read_event_into(&mut buf) {
                Ok(Event::Start(ref e)) => {
                    if skip_depth > 0 {
                        skip_depth += 1;
                    } else if local_name(e.name().as_ref()) == "Override"
                        && override_matches(e, &removed_lower)
                    {
                        changed = true;
                        skip_depth = 1;
                    } else {
                        let _ = writer.write_event(Event::Start(e.clone()));
                    }
                }
                Ok(Event::Empty(ref e)) => {
                    if skip_depth == 0 {
                        if local_name(e.name().as_ref()) == "Override"
                            && override_matches(e, &removed_lower)
                        {
                            changed = true;
                        } else {
                            let _ = writer.write_event(Event::Empty(e.clone()));
                        }
                    }
                }
                Ok(Event::End(ref e)) => {
                    if skip_depth > 0 {
                        skip_depth -= 1;
                    } else {
                        let _ = writer.write_event(Event::End(e.clone()));
                    }
                }
                Ok(Event::Eof) => break,
                Ok(ev) => {
                    if skip_depth == 0 {
                        let _ = writer.write_event(ev);
                    }
                }
                Err(_) => return,
            }
            buf.clear();
        }

        if changed {
            if let Ok(out) = String::from_utf8(writer.into_inner().into_inner()) {
                self.write_text("[Content_Types].xml", &out);
            }
        }
    }

    pub fn remove_parts(&mut self, owner_part: &str, parts: &[String]) -> Vec<String> {
        let mut actually_removed = Vec::new();
        for part in parts {
            if self.remove(part) {
                actually_removed.push(part.clone());
            }
            self.remove(&Self::rels_path_for(part));
        }
        if actually_removed.is_empty() {
            return Vec::new();
        }
        let ids = self.remove_relationships_to(owner_part, &actually_removed);
        self.remove_content_type_overrides(&actually_removed);
        ids
    }
}

fn attr_value(e: &BytesStart<'_>, target_local: &str) -> Option<String> {
    for attr in e.attributes().flatten() {
        if local_name(attr.key.as_ref()) == target_local {
            return attr.unescape_value().ok().map(|s| s.into_owned());
        }
    }
    None
}

fn rel_matches(
    e: &BytesStart<'_>,
    owner_part: &str,
    removed_lower: &HashSet<String>,
    dropped_ids: &mut Vec<String>,
) -> bool {
    let Some(target) = attr_value(e, "Target") else {
        return false;
    };
    let Some(resolved) = OfficePackage::resolve_target(owner_part, &target) else {
        return false;
    };
    if removed_lower.contains(&resolved.to_ascii_lowercase()) {
        if let Some(id) = attr_value(e, "Id") {
            dropped_ids.push(id);
        }
        true
    } else {
        false
    }
}

fn override_matches(e: &BytesStart<'_>, removed_lower: &HashSet<String>) -> bool {
    let Some(part_name) = attr_value(e, "PartName") else {
        return false;
    };
    let trimmed = part_name.trim_start_matches('/').to_ascii_lowercase();
    removed_lower.contains(&trimmed)
}

fn word_body_parts(package: &OfficePackage) -> Vec<String> {
    package
        .names()
        .into_iter()
        .filter(|name| {
            if let Some(leaf) = name.strip_prefix("word/") {
                if !leaf.ends_with(".xml") || leaf.contains('/') {
                    return false;
                }
                return leaf == "document.xml"
                    || leaf.starts_with("header")
                    || leaf.starts_with("footer")
                    || leaf == "footnotes.xml"
                    || leaf == "endnotes.xml";
            }
            false
        })
        .collect()
}

pub fn remove_comments(package: &mut OfficePackage) -> usize {
    let mut removed = 0;
    let present: Vec<String> = COMMENT_PARTS
        .iter()
        .filter(|&&p| package.contains(p))
        .map(|&p| p.to_string())
        .collect();

    for body in word_body_parts(package) {
        let Some(xml) = package.read_text(&body) else {
            continue;
        };
        let (cleaned, count) = strip_comment_anchors(&xml);
        if count > 0 {
            package.write_text(&body, &cleaned);
            removed += count;
        }
    }

    if !present.is_empty() {
        package.remove_parts("word/document.xml", &present);
        removed += present.len();
    }
    removed
}

fn strip_comment_anchors(xml: &str) -> (String, usize) {
    let mut reader = Reader::from_str(xml);
    let mut writer = Writer::new(Cursor::new(Vec::new()));
    let mut buf = Vec::new();
    let mut removed = 0;

    // Buffer a `<w:r>...</w:r>` run so we can drop the whole run if it contains
    // a `<w:commentReference/>`, matching Word's valid OOXML structure.
    let mut in_run = false;
    let mut run_depth: usize = 0;
    let mut run_has_comment_ref = false;
    let mut run_events: Vec<Event<'static>> = Vec::new();
    let mut skip_anchor_depth: usize = 0;

    loop {
        let ev = match reader.read_event_into(&mut buf) {
            Ok(Event::Eof) => break,
            Ok(e) => e.into_owned(),
            Err(_) => return (xml.to_string(), 0),
        };
        buf.clear();

        if skip_anchor_depth > 0 {
            match ev {
                Event::Start(_) => skip_anchor_depth += 1,
                Event::End(_) => skip_anchor_depth -= 1,
                _ => {}
            }
            continue;
        }

        if !in_run {
            match &ev {
                Event::Start(e)
                    if matches!(
                        local_name(e.name().as_ref()),
                        "commentRangeStart" | "commentRangeEnd" | "commentReference"
                    ) =>
                {
                    skip_anchor_depth = 1;
                    removed += 1;
                    continue;
                }
                Event::Empty(e)
                    if matches!(
                        local_name(e.name().as_ref()),
                        "commentRangeStart" | "commentRangeEnd" | "commentReference"
                    ) =>
                {
                    removed += 1;
                    continue;
                }
                Event::Start(e) if local_name(e.name().as_ref()) == "r" => {
                    in_run = true;
                    run_depth = 1;
                    run_has_comment_ref = false;
                    run_events.clear();
                    run_events.push(ev);
                    continue;
                }
                _ => {
                    let _ = writer.write_event(ev);
                }
            }
        } else {
            match &ev {
                Event::Start(e) => {
                    run_depth += 1;
                    if local_name(e.name().as_ref()) == "commentReference" {
                        run_has_comment_ref = true;
                    }
                    run_events.push(ev);
                }
                Event::Empty(e) => {
                    if local_name(e.name().as_ref()) == "commentReference" {
                        run_has_comment_ref = true;
                    }
                    run_events.push(ev);
                }
                Event::End(_) => {
                    run_depth -= 1;
                    run_events.push(ev);
                    if run_depth == 0 {
                        in_run = false;
                        if run_has_comment_ref {
                            removed += 1;
                        } else {
                            for re in run_events.drain(..) {
                                let _ = writer.write_event(re);
                            }
                        }
                        run_events.clear();
                    }
                }
                _ => run_events.push(ev),
            }
        }
    }

    if removed == 0 {
        (xml.to_string(), 0)
    } else {
        let out = String::from_utf8(writer.into_inner().into_inner())
            .unwrap_or_else(|_| xml.to_string());
        (out, removed)
    }
}

pub fn remove_speaker_notes(package: &mut OfficePackage) -> usize {
    let notes: Vec<String> = package
        .names()
        .into_iter()
        .filter(|n| n.starts_with("ppt/notesSlides/") && n.ends_with(".xml"))
        .collect();
    if notes.is_empty() {
        return 0;
    }

    let slides: Vec<String> = package
        .names()
        .into_iter()
        .filter(|n| n.starts_with("ppt/slides/") && n.ends_with(".xml"))
        .collect();
    for slide in &slides {
        package.remove_relationships_to(slide, &notes);
    }
    for note in &notes {
        package.remove(note);
        package.remove(&OfficePackage::rels_path_for(note));
    }
    package.remove_content_type_overrides(&notes);
    notes.len()
}

pub fn accept_tracked_changes(package: &mut OfficePackage) -> usize {
    let mut applied = 0;

    for body in word_body_parts(package) {
        let Some(xml) = package.read_text(&body) else {
            continue;
        };
        let (cleaned, count) = rewrite_tracked_changes_xml(&xml);
        if count > 0 {
            package.write_text(&body, &cleaned);
            applied += count;
        }
    }

    // Also strip w:rsids / w:rsid* attributes in word/settings.xml and body parts
    let mut rsid_targets = word_body_parts(package);
    if package.contains("word/settings.xml") {
        rsid_targets.push("word/settings.xml".to_string());
    }
    for part in rsid_targets {
        let Some(xml) = package.read_text(&part) else {
            continue;
        };
        let (cleaned, count) = strip_rsids_xml(&xml);
        if count > 0 {
            package.write_text(&part, &cleaned);
            applied += count;
        }
    }

    applied
}

fn is_drop_subtree_tag(local: &str) -> bool {
    matches!(local, "del" | "moveFrom") || CHANGE_RECORD_LOCALS.contains(&local)
}

fn is_unwrap_tag(local: &str) -> bool {
    matches!(local, "ins" | "moveTo")
}

fn rewrite_tracked_changes_xml(xml: &str) -> (String, usize) {
    let mut reader = Reader::from_str(xml);
    let mut writer = Writer::new(Cursor::new(Vec::new()));
    let mut buf = Vec::new();
    let mut applied = 0;
    let mut drop_depth: usize = 0;
    // Stack tracking whether each open element is unwrapped (true) or kept (false)
    let mut unwrap_stack: Vec<bool> = Vec::new();

    loop {
        let ev = match reader.read_event_into(&mut buf) {
            Ok(Event::Eof) => break,
            Ok(e) => e.into_owned(),
            Err(_) => return (xml.to_string(), 0),
        };
        buf.clear();

        if drop_depth > 0 {
            match ev {
                Event::Start(_) => drop_depth += 1,
                Event::End(_) => drop_depth -= 1,
                _ => {}
            }
            continue;
        }

        match ev {
            Event::Start(ref e) => {
                let qname = e.name();
                let loc = local_name(qname.as_ref());
                if is_drop_subtree_tag(loc) {
                    drop_depth = 1;
                    applied += 1;
                } else if is_unwrap_tag(loc) {
                    unwrap_stack.push(true);
                    applied += 1;
                } else {
                    unwrap_stack.push(false);
                    let _ = writer.write_event(ev);
                }
            }
            Event::Empty(ref e) => {
                let qname = e.name();
                let loc = local_name(qname.as_ref());
                if is_drop_subtree_tag(loc) || is_unwrap_tag(loc) {
                    applied += 1;
                } else {
                    let _ = writer.write_event(ev);
                }
            }
            Event::End(_) => {
                let unwrapped = unwrap_stack.pop().unwrap_or(false);
                if !unwrapped {
                    let _ = writer.write_event(ev);
                }
            }
            other => {
                let _ = writer.write_event(other);
            }
        }
    }

    if applied == 0 {
        (xml.to_string(), 0)
    } else {
        let out = String::from_utf8(writer.into_inner().into_inner())
            .unwrap_or_else(|_| xml.to_string());
        (out, applied)
    }
}

fn strip_rsids_xml(xml: &str) -> (String, usize) {
    let mut reader = Reader::from_str(xml);
    let mut writer = Writer::new(Cursor::new(Vec::new()));
    let mut buf = Vec::new();
    let mut removed = 0;
    let mut drop_depth: usize = 0;

    loop {
        let ev = match reader.read_event_into(&mut buf) {
            Ok(Event::Eof) => break,
            Ok(e) => e.into_owned(),
            Err(_) => return (xml.to_string(), 0),
        };
        buf.clear();

        if drop_depth > 0 {
            match ev {
                Event::Start(_) => drop_depth += 1,
                Event::End(_) => drop_depth -= 1,
                _ => {}
            }
            continue;
        }

        match ev {
            Event::Start(ref e) => {
                if local_name(e.name().as_ref()) == "rsids" {
                    drop_depth = 1;
                    removed += 1;
                } else {
                    let (rebuilt, r) = strip_rsid_attrs(e);
                    removed += r;
                    let _ = writer.write_event(Event::Start(rebuilt));
                }
            }
            Event::Empty(ref e) => {
                if local_name(e.name().as_ref()) == "rsids" {
                    removed += 1;
                } else {
                    let (rebuilt, r) = strip_rsid_attrs(e);
                    removed += r;
                    let _ = writer.write_event(Event::Empty(rebuilt));
                }
            }
            other => {
                let _ = writer.write_event(other);
            }
        }
    }

    if removed == 0 {
        (xml.to_string(), 0)
    } else {
        let out = String::from_utf8(writer.into_inner().into_inner())
            .unwrap_or_else(|_| xml.to_string());
        (out, removed)
    }
}

fn strip_rsid_attrs(e: &BytesStart<'_>) -> (BytesStart<'static>, usize) {
    let name_str = String::from_utf8_lossy(e.name().as_ref()).into_owned();
    let mut rebuilt = BytesStart::new(name_str);
    let mut removed = 0;
    for attr in e.attributes().flatten() {
        let loc = local_name(attr.key.as_ref());
        if loc.starts_with("rsid") {
            removed += 1;
        } else {
            rebuilt.push_attribute((attr.key.as_ref(), attr.value.as_ref()));
        }
    }
    (rebuilt.into_owned(), removed)
}

pub fn find_hidden_sheets(package: &OfficePackage) -> Vec<String> {
    let Some(xml) = package.read_text("xl/workbook.xml") else {
        return Vec::new();
    };
    let mut names = Vec::new();
    let mut reader = Reader::from_str(&xml);
    let mut buf = Vec::new();
    loop {
        match reader.read_event_into(&mut buf) {
            Ok(Event::Start(ref e)) | Ok(Event::Empty(ref e)) => {
                if local_name(e.name().as_ref()) == "sheet" {
                    if let Some(state) = attr_value(e, "state") {
                        if state == "hidden" || state == "veryHidden" {
                            let name = attr_value(e, "name")
                                .unwrap_or_else(|| "(unnamed)".to_string());
                            names.push(name);
                        }
                    }
                }
            }
            Ok(Event::Eof) | Err(_) => break,
            _ => {}
        }
        buf.clear();
    }
    names
}

pub fn remove_hidden_sheets(package: &mut OfficePackage) -> usize {
    const WORKBOOK_PART: &str = "xl/workbook.xml";
    let Some(xml) = package.read_text(WORKBOOK_PART) else {
        return 0;
    };

    // Map rId -> target part path from xl/_rels/workbook.xml.rels
    let mut targets: HashMap<String, String> = HashMap::new();
    if let Some(rels_xml) = package.read_text(&OfficePackage::rels_path_for(WORKBOOK_PART)) {
        let mut r = Reader::from_str(&rels_xml);
        let mut b = Vec::new();
        loop {
            match r.read_event_into(&mut b) {
                Ok(Event::Start(ref e)) | Ok(Event::Empty(ref e)) => {
                    if local_name(e.name().as_ref()) == "Relationship" {
                        if let (Some(id), Some(target)) =
                            (attr_value(e, "Id"), attr_value(e, "Target"))
                        {
                            if let Some(resolved) =
                                OfficePackage::resolve_target(WORKBOOK_PART, &target)
                            {
                                targets.insert(id, resolved);
                            }
                        }
                    }
                }
                Ok(Event::Eof) | Err(_) => break,
                _ => {}
            }
            b.clear();
        }
    }

    let mut reader = Reader::from_str(&xml);
    let mut writer = Writer::new(Cursor::new(Vec::new()));
    let mut buf = Vec::new();
    let mut doomed_parts = Vec::new();
    let mut removed = 0;
    let mut skip_depth: usize = 0;

    loop {
        let ev = match reader.read_event_into(&mut buf) {
            Ok(Event::Eof) => break,
            Ok(e) => e.into_owned(),
            Err(_) => return 0,
        };
        buf.clear();

        if skip_depth > 0 {
            match ev {
                Event::Start(_) => skip_depth += 1,
                Event::End(_) => skip_depth -= 1,
                _ => {}
            }
            continue;
        }

        match ev {
            Event::Start(ref e) => {
                if local_name(e.name().as_ref()) == "sheet"
                    && matches!(
                        attr_value(e, "state").as_deref(),
                        Some("hidden" | "veryHidden")
                    )
                {
                    if let Some(rid) = attr_value(e, "id") {
                        if let Some(part) = targets.get(&rid) {
                            doomed_parts.push(part.clone());
                        }
                    }
                    removed += 1;
                    skip_depth = 1;
                } else {
                    let _ = writer.write_event(ev);
                }
            }
            Event::Empty(ref e) => {
                if local_name(e.name().as_ref()) == "sheet"
                    && matches!(
                        attr_value(e, "state").as_deref(),
                        Some("hidden" | "veryHidden")
                    )
                {
                    if let Some(rid) = attr_value(e, "id") {
                        if let Some(part) = targets.get(&rid) {
                            doomed_parts.push(part.clone());
                        }
                    }
                    removed += 1;
                } else {
                    let _ = writer.write_event(ev);
                }
            }
            other => {
                let _ = writer.write_event(other);
            }
        }
    }

    if removed == 0 {
        return 0;
    }
    if let Ok(out) = String::from_utf8(writer.into_inner().into_inner()) {
        package.write_text(WORKBOOK_PART, &out);
    }
    if !doomed_parts.is_empty() {
        package.remove_parts(WORKBOOK_PART, &doomed_parts);
    }
    removed
}

/// Inspects an Office/ODF package without modifying it.
pub fn inspect_office(path: &Path) -> (Vec<MetadataField>, Vec<String>) {
    let mut fields = Vec::new();
    let mut warnings = Vec::new();
    let Ok(package) = OfficePackage::load(path) else {
        return (fields, warnings);
    };
    let odf = is_odf_file(path);

    for name in package.names() {
        if replacement_for(&name, odf).is_some() {
            if let Some(xml) = package.read_text(&name) {
                for (k, v) in describe_properties(&xml) {
                    let cat = if matches!(
                        k.to_ascii_lowercase().as_str(),
                        "creator" | "lastmodifiedby" | "initial-creator" | "company" | "manager"
                    ) {
                        MetadataCategory::Author
                    } else {
                        MetadataCategory::Document
                    };
                    fields.push(MetadataField {
                        category: cat,
                        group: name.clone(),
                        name: k,
                        value: v,
                        sensitive: true,
                    });
                }
            }
        }
    }

    if !odf {
        let hidden = find_hidden_sheets(&package);
        if !hidden.is_empty() {
            let joined = hidden.join(", ");
            warnings.push(format!("Hidden worksheets: {joined}"));
            fields.push(MetadataField {
                category: MetadataCategory::Document,
                group: "Workbook".into(),
                name: "HiddenSheets".into(),
                value: joined,
                sensitive: true,
            });
        }

        if COMMENT_PARTS.iter().any(|&p| package.contains(p)) {
            fields.push(MetadataField {
                category: MetadataCategory::Document,
                group: "Word".into(),
                name: "Comments".into(),
                value: "Present".into(),
                sensitive: true,
            });
        }

        let notes_count = package
            .names()
            .iter()
            .filter(|n| n.starts_with("ppt/notesSlides/") && n.ends_with(".xml"))
            .count();
        if notes_count > 0 {
            fields.push(MetadataField {
                category: MetadataCategory::Document,
                group: "PowerPoint".into(),
                name: "SpeakerNotes".into(),
                value: format!("{notes_count} slide(s)"),
                sensitive: true,
            });
        }

        for body in word_body_parts(&package) {
            if let Some(xml) = package.read_text(&body) {
                if xml.contains("<w:ins") || xml.contains("<w:del") || xml.contains("rsid") {
                    fields.push(MetadataField {
                        category: MetadataCategory::Document,
                        group: "Word".into(),
                        name: "TrackedChanges".into(),
                        value: "Revisions / session IDs present".into(),
                        sensitive: true,
                    });
                    break;
                }
            }
        }
    }

    (fields, warnings)
}

pub struct OfficeCleanReport {
    pub succeeded: bool,
    pub message: String,
    pub findings: Vec<Finding>,
}

pub fn clean_office_file(path: &Path, docs: &DocumentOptions) -> OfficeCleanReport {
    let mut findings = Vec::new();
    if !path.is_file() {
        return OfficeCleanReport {
            succeeded: false,
            message: "File does not exist.".into(),
            findings,
        };
    }

    let mut package = match OfficePackage::load(path) {
        Ok(p) => p,
        Err(e) => {
            return OfficeCleanReport {
                succeeded: false,
                message: format!("{}: {e}", path.display()),
                findings,
            };
        }
    };

    let odf = is_odf_file(path);
    let mut cleared = Vec::new();
    let mut details = Vec::new();
    let mut actions = Vec::new();

    // 1. Metadata property parts (always safe)
    for name in package.names() {
        if let Some(replacement) = replacement_for(&name, odf) {
            if let Some(xml) = package.read_text(&name) {
                for (k, v) in describe_properties(&xml) {
                    details.push(format!("{k}={v}"));
                }
            }
            cleared.push(name.clone());
            package.write_text(&name, replacement);
        }
    }

    // 2. Content sanitization (opt-in)
    if !odf {
        if docs.remove_comments {
            let count = remove_comments(&mut package);
            if count > 0 {
                actions.push(format!("removed comments ({count} item(s))"));
            }
        }
        if docs.remove_speaker_notes {
            let count = remove_speaker_notes(&mut package);
            if count > 0 {
                actions.push(format!("removed {count} speaker notes slide(s)"));
            }
        }
        if docs.accept_tracked_changes {
            let count = accept_tracked_changes(&mut package);
            if count > 0 {
                actions.push(format!("accepted tracked changes ({count} revision item(s))"));
            }
        }
        let hidden = find_hidden_sheets(&package);
        if !hidden.is_empty() {
            if docs.remove_hidden_sheets {
                let count = remove_hidden_sheets(&mut package);
                actions.push(format!("removed {count} hidden worksheet(s)"));
                findings.push(Finding::new(
                    "document",
                    format!("{count} hidden worksheet(s)"),
                    FindingAction::RemovedOptIn,
                    format!("removed on request: {}", hidden.join(", ")),
                ));
            } else {
                findings.push(Finding::new(
                    "document",
                    format!("{} hidden worksheet(s)", hidden.len()),
                    FindingAction::Reported,
                    format!(
                        "not removed; visible sheets may reference them: {}",
                        hidden.join(", ")
                    ),
                ));
            }
        }
    }

    let tmp_path = path.with_extension(format!(
        "wipeit-tmp.{}",
        path.extension().and_then(|e| e.to_str()).unwrap_or("zip")
    ));
    if let Err(e) = package.save(&tmp_path) {
        let _ = fs::remove_file(&tmp_path);
        return OfficeCleanReport {
            succeeded: false,
            message: format!("{}: failed to write package: {e}", path.display()),
            findings,
        };
    }

    // Atomic replacement once the full archive exists on disk.
    if let Err(e) = fs::remove_file(path).and_then(|_| fs::rename(&tmp_path, path)) {
        let _ = fs::remove_file(&tmp_path);
        return OfficeCleanReport {
            succeeded: false,
            message: format!("{}: failed to replace original: {e}", path.display()),
            findings,
        };
    }

    let mut msg = if cleared.is_empty() {
        findings.push(Finding::new(
            "document",
            "document properties",
            FindingAction::Reported,
            "package contained no property parts",
        ));
        format!("{}: no document properties present", path.display())
    } else {
        findings.push(Finding::new(
            "document",
            "document properties",
            FindingAction::Removed,
            if details.is_empty() {
                format!("cleared {}", cleared.join(", "))
            } else {
                format!("cleared {}", details.join("; "))
            },
        ));
        format!(
            "{}: document properties cleared ({})",
            path.display(),
            cleared.join(", ")
        )
    };

    if !actions.is_empty() {
        let joined = actions.join("; ");
        msg.push_str(&format!("\n  content: {joined}"));
        findings.push(Finding::new(
            "document",
            "content sanitization",
            FindingAction::RemovedOptIn,
            joined,
        ));
    }

    findings.push(Finding::new(
        "document",
        "zip entry timestamps",
        FindingAction::Removed,
        "normalized to 2000-01-01",
    ));

    OfficeCleanReport {
        succeeded: true,
        message: msg,
        findings,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use tempfile::tempdir;

    fn make_zip(path: &Path, files: &[(&str, &str)]) {
        let f = File::create(path).unwrap();
        let mut w = ZipWriter::new(f);
        let opts = SimpleFileOptions::default().compression_method(CompressionMethod::Deflated);
        for (name, content) in files {
            w.start_file(*name, opts).unwrap();
            w.write_all(content.as_bytes()).unwrap();
        }
        w.finish().unwrap();
    }

    #[test]
    fn cleans_docx_properties_comments_tracked_changes_and_rsids() {
        let dir = tempdir().unwrap();
        let docx = dir.path().join("contract.docx");
        make_zip(
            &docx,
            &[
                (
                    "[Content_Types].xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
  <Override PartName="/word/comments.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.comments+xml"/>
</Types>"#,
                ),
                (
                    "docProps/core.xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/">
  <dc:creator>Alice Secret</dc:creator>
  <cp:lastModifiedBy>Bob Reviewer</cp:lastModifiedBy>
</cp:coreProperties>"#,
                ),
                (
                    "docProps/app.xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties">
  <Company>Secret Corp</Company>
  <Application>Microsoft Office Word</Application>
</Properties>"#,
                ),
                (
                    "word/_rels/document.xml.rels",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments" Target="comments.xml"/>
</Relationships>"#,
                ),
                (
                    "word/comments.xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?><w:comments xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:comment w:id="0"><w:p><w:r><w:t>Private note</w:t></w:r></w:p></w:comment></w:comments>"#,
                ),
                (
                    "word/settings.xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?><w:settings xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:rsids><w:rsidRoot w:val="00A1B2C3"/></w:rsids></w:settings>"#,
                ),
                (
                    "word/document.xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
  <w:body>
    <w:p w:rsidR="00A1B2C3">
      <w:commentRangeStart w:id="0"/>
      <w:r><w:t>Keep </w:t></w:r>
      <w:del w:author="Alice"><w:r><w:delText>OLD</w:delText></w:r></w:del>
      <w:ins w:author="Bob"><w:r><w:t>NEW</w:t></w:r></w:ins>
      <w:commentRangeEnd w:id="0"/>
      <w:r><w:commentReference w:id="0"/></w:r>
    </w:p>
  </w:body>
</w:document>"#,
                ),
            ],
        );

        let docs = DocumentOptions {
            remove_comments: true,
            accept_tracked_changes: true,
            ..Default::default()
        };
        let report = clean_office_file(&docx, &docs);
        assert!(report.succeeded);

        let pkg = OfficePackage::load(&docx).unwrap();
        assert!(!pkg.contains("word/comments.xml"));
        let core = pkg.read_text(CORE_PART).unwrap();
        assert!(!core.contains("Alice Secret"));
        let app = pkg.read_text(APP_PART).unwrap();
        assert!(!app.contains("Secret Corp"));
        let doc_xml = pkg.read_text("word/document.xml").unwrap();
        assert!(doc_xml.contains("Keep "));
        assert!(doc_xml.contains("NEW"));
        assert!(!doc_xml.contains("OLD"));
        assert!(!doc_xml.contains("commentRangeStart"));
        assert!(!doc_xml.contains("commentReference"));
        assert!(!doc_xml.contains("rsidR"));
        let settings = pkg.read_text("word/settings.xml").unwrap();
        assert!(!settings.contains("rsids"));
        let ct = pkg.read_text("[Content_Types].xml").unwrap();
        assert!(!ct.contains("comments.xml"));
    }

    #[test]
    fn reports_and_removes_hidden_xlsx_sheets() {
        let dir = tempdir().unwrap();
        let xlsx = dir.path().join("budget.xlsx");
        make_zip(
            &xlsx,
            &[
                (
                    "[Content_Types].xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
  <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
</Types>"#,
                ),
                (
                    "docProps/core.xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?><cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:creator>Finance</dc:creator></cp:coreProperties>"#,
                ),
                (
                    "xl/workbook.xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
  <sheets>
    <sheet name="Public" sheetId="1" r:id="rId1"/>
    <sheet name="Salaries" sheetId="2" state="veryHidden" r:id="rId2"/>
  </sheets>
</workbook>"#,
                ),
                (
                    "xl/_rels/workbook.xml.rels",
                    r#"<?xml version="1.0" encoding="UTF-8"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/>
</Relationships>"#,
                ),
                ("xl/worksheets/sheet1.xml", "<worksheet/>"),
                ("xl/worksheets/sheet2.xml", "<worksheet><secret/></worksheet>"),
            ],
        );

        // First clean without RemoveHiddenSheets -> reported, not removed
        let rep1 = clean_office_file(&xlsx, &DocumentOptions::default());
        assert!(rep1.succeeded);
        assert!(rep1.findings.iter().any(|f| f.action == FindingAction::Reported && f.detail.contains("Salaries")));
        assert!(OfficePackage::load(&xlsx).unwrap().contains("xl/worksheets/sheet2.xml"));

        // Second clean with RemoveHiddenSheets -> removed cleanly
        let rep2 = clean_office_file(
            &xlsx,
            &DocumentOptions {
                remove_hidden_sheets: true,
                ..Default::default()
            },
        );
        assert!(rep2.succeeded);
        let pkg = OfficePackage::load(&xlsx).unwrap();
        assert!(!pkg.contains("xl/worksheets/sheet2.xml"));
        assert!(!pkg.read_text("xl/workbook.xml").unwrap().contains("Salaries"));
    }

    #[test]
    fn removes_pptx_speaker_notes() {
        let dir = tempdir().unwrap();
        let pptx = dir.path().join("deck.pptx");
        make_zip(
            &pptx,
            &[
                (
                    "[Content_Types].xml",
                    r#"<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Override PartName="/ppt/notesSlides/notesSlide1.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.notesSlide+xml"/></Types>"#,
                ),
                ("ppt/slides/slide1.xml", "<p:sld/>"),
                (
                    "ppt/slides/_rels/slide1.xml.rels",
                    r#"<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesSlide" Target="../notesSlides/notesSlide1.xml"/></Relationships>"#,
                ),
                ("ppt/notesSlides/notesSlide1.xml", "<p:notes>Confidential script</p:notes>"),
            ],
        );

        let rep = clean_office_file(
            &pptx,
            &DocumentOptions {
                remove_speaker_notes: true,
                ..Default::default()
            },
        );
        assert!(rep.succeeded);
        let pkg = OfficePackage::load(&pptx).unwrap();
        assert!(!pkg.contains("ppt/notesSlides/notesSlide1.xml"));
        assert!(!pkg.read_text("ppt/slides/_rels/slide1.xml.rels").unwrap().contains("notesSlide1"));
    }
}
