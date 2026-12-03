/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/. */

use std::cell::Cell;

use dom_struct::dom_struct;
use js::context::JSContext;
use script_bindings::cell::DomRefCell;
use script_bindings::reflector::reflect_dom_object_with_proto;
use script_bindings::script_runtime::temp_cx;
use stylo_atoms::Atom;

use crate::dom::bindings::buffer_source::get_buffer_source_copy;
use crate::dom::bindings::codegen::Bindings::MediaSourceBinding::ReadyState;
use crate::dom::bindings::codegen::Bindings::SourceBufferBinding::{
    AppendMode, SourceBufferMethods,
};
use crate::dom::bindings::codegen::UnionTypes::ArrayBufferViewOrArrayBuffer;
use crate::dom::bindings::error::{Error, ErrorResult, Fallible};
use crate::dom::bindings::inheritance::Castable;
use crate::dom::bindings::num::Finite;
use crate::dom::bindings::refcounted::Trusted;
use crate::dom::bindings::reflector::DomGlobal;
use crate::dom::bindings::root::{Dom, DomRoot};
use crate::dom::bindings::str::DOMString;
use crate::dom::eventtarget::EventTarget;
use crate::dom::globalscope::GlobalScope;
use crate::dom::media::mediasource::MediaSource;
use crate::dom::timeranges::{TimeRanges, TimeRangesContainer};

#[dom_struct]
pub(crate) struct SourceBuffer {
    eventtarget: EventTarget,
    media_source: Dom<MediaSource>,
    mime_type: DomRefCell<DOMString>,
    #[ignore_malloc_size_of = "WebIDL enum"]
    mode: Cell<AppendMode>,
    updating: Cell<bool>,
    timestamp_offset: Cell<f64>,
    append_window_start: Cell<f64>,
    append_window_end: Cell<f64>,
    track_id: usize,
    buffered: DomRefCell<TimeRangesContainer>,
}

impl SourceBuffer {
    pub(crate) fn new_inherited(
        media_source: &MediaSource,
        mime_type: DOMString,
        track_id: usize,
    ) -> SourceBuffer {
        SourceBuffer {
            eventtarget: EventTarget::new_inherited(),
            media_source: Dom::from_ref(media_source),
            mime_type: DomRefCell::new(mime_type),
            mode: Cell::new(AppendMode::Segments),
            updating: Cell::new(false),
            timestamp_offset: Cell::new(0.0),
            append_window_start: Cell::new(0.0),
            append_window_end: Cell::new(f64::INFINITY),
            track_id,
            buffered: DomRefCell::new(TimeRangesContainer::default()),
        }
    }

    pub(crate) fn new(
        cx: &mut JSContext,
        global: &GlobalScope,
        media_source: &MediaSource,
        mime_type: DOMString,
        track_id: usize,
    ) -> DomRoot<SourceBuffer> {
        reflect_dom_object_with_proto(
            cx,
            Box::new(SourceBuffer::new_inherited(
                media_source,
                mime_type,
                track_id,
            )),
            global,
            None,
        )
    }

    pub(crate) fn is_updating(&self) -> bool {
        self.updating.get()
    }

    pub(crate) fn update_buffered(&self, ranges: TimeRangesContainer) {
        *self.buffered.borrow_mut() = ranges;
    }

    fn check_attached_and_idle(&self) -> ErrorResult {
        if !self.media_source.is_attached_buffer(self) {
            return Err(Error::InvalidState(None));
        }
        if self.updating.get() {
            return Err(Error::InvalidState(None));
        }
        Ok(())
    }

    fn queue_update_events(&self, success: bool) {
        let this = Trusted::new(self);
        self.global()
            .task_manager()
            .media_element_task_source()
            .queue(task!(source_buffer_update_end: move |cx| {
                let this = this.root();
                this.updating.set(false);
                if success {
                    this.upcast::<EventTarget>().fire_event(cx, Atom::from("update"));
                } else {
                    this.upcast::<EventTarget>().fire_event(cx, atom!("error"));
                }
                this.upcast::<EventTarget>().fire_event(cx, Atom::from("updateend"));
            }));
    }
}

impl SourceBufferMethods<crate::DomTypeHolder> for SourceBuffer {
    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-mode>
    fn Mode(&self) -> AppendMode {
        self.mode.get()
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-mode>
    fn SetMode(&self, value: AppendMode) -> ErrorResult {
        self.check_attached_and_idle()?;
        self.media_source.reopen_if_ended();
        self.mode.set(value);
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-updating>
    fn Updating(&self) -> bool {
        self.updating.get()
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-buffered>
    #[expect(unsafe_code)]
    fn GetBuffered(&self) -> Fallible<DomRoot<TimeRanges>> {
        if !self.media_source.is_attached_buffer(self) {
            return Err(Error::InvalidState(None));
        }
        let mut cx = unsafe { temp_cx() };
        if let Some(player_ranges) = self.media_source.player_buffered() {
            return Ok(TimeRanges::new(
                &mut cx,
                self.global().as_window(),
                player_ranges,
            ));
        }
        Ok(TimeRanges::new(
            &mut cx,
            self.global().as_window(),
            self.buffered.borrow().clone(),
        ))
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-timestampoffset>
    fn TimestampOffset(&self) -> Finite<f64> {
        Finite::wrap(self.timestamp_offset.get())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-timestampoffset>
    fn SetTimestampOffset(&self, value: Finite<f64>) -> ErrorResult {
        self.check_attached_and_idle()?;
        self.media_source.reopen_if_ended();
        self.timestamp_offset.set(*value);
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-appendwindowstart>
    fn AppendWindowStart(&self) -> Finite<f64> {
        Finite::wrap(self.append_window_start.get())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-appendwindowstart>
    fn SetAppendWindowStart(&self, value: Finite<f64>) -> ErrorResult {
        self.check_attached_and_idle()?;
        let val = *value;
        if val < 0.0 || val >= self.append_window_end.get() {
            return Err(Error::Type(c"Invalid appendWindowStart".to_owned()));
        }
        self.append_window_start.set(val);
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-appendwindowend>
    fn AppendWindowEnd(&self) -> f64 {
        self.append_window_end.get()
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-appendwindowend>
    fn SetAppendWindowEnd(&self, value: f64) -> ErrorResult {
        self.check_attached_and_idle()?;
        if value.is_nan() || value <= self.append_window_start.get() {
            return Err(Error::Type(c"Invalid appendWindowEnd".to_owned()));
        }
        self.append_window_end.set(value);
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-appendbuffer>
    fn AppendBuffer(&self, data: ArrayBufferViewOrArrayBuffer) -> ErrorResult {
        self.check_attached_and_idle()?;
        if self.media_source.ready_state() == ReadyState::Closed {
            return Err(Error::InvalidState(None));
        }
        self.media_source.reopen_if_ended();

        let bytes = get_buffer_source_copy((&data).into());
        self.updating.set(true);

        let this = Trusted::new(self);
        self.global()
            .task_manager()
            .media_element_task_source()
            .queue(task!(source_buffer_update_start: move |cx| {
                let this = this.root();
                this.upcast::<EventTarget>().fire_event(cx, Atom::from("updatestart"));
            }));

        let pushed = self.media_source.push_buffer_data(self.track_id, bytes);
        self.queue_update_events(pushed.is_ok());
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-abort>
    fn Abort(&self) -> ErrorResult {
        if !self.media_source.is_attached_buffer(self) {
            return Err(Error::InvalidState(None));
        }
        if self.media_source.ready_state() != ReadyState::Open {
            return Err(Error::InvalidState(None));
        }
        if self.updating.get() {
            self.updating.set(false);
            let this = Trusted::new(self);
            self.global()
                .task_manager()
                .media_element_task_source()
                .queue(task!(source_buffer_abort: move |cx| {
                    let this = this.root();
                    this.upcast::<EventTarget>().fire_event(cx, atom!("abort"));
                    this.upcast::<EventTarget>().fire_event(cx, Atom::from("updateend"));
                }));
        }
        self.append_window_start.set(0.0);
        self.append_window_end.set(f64::INFINITY);
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-changetype>
    fn ChangeType(&self, type_: DOMString) -> ErrorResult {
        if type_.is_empty() {
            return Err(Error::Type(c"Empty MIME type".to_owned()));
        }
        self.check_attached_and_idle()?;
        if !MediaSource::is_type_supported(&type_.str()) {
            return Err(Error::NotSupported(None));
        }
        self.media_source.reopen_if_ended();
        *self.mime_type.borrow_mut() = type_;
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-sourcebuffer-remove>
    fn Remove(&self, start: Finite<f64>, end: f64) -> ErrorResult {
        self.check_attached_and_idle()?;
        let start_val = *start;
        if start_val < 0.0 || end.is_nan() || end <= start_val {
            return Err(Error::Type(c"Invalid remove range".to_owned()));
        }
        self.media_source.reopen_if_ended();
        self.updating.set(true);

        let this = Trusted::new(self);
        self.global()
            .task_manager()
            .media_element_task_source()
            .queue(task!(source_buffer_remove_start: move |cx| {
                let this = this.root();
                this.upcast::<EventTarget>().fire_event(cx, Atom::from("updatestart"));
            }));

        self.queue_update_events(true);
        Ok(())
    }

    // https://w3c.github.io/media-source/#dom-sourcebuffer-onupdatestart
    event_handler!(updatestart, GetOnupdatestart, SetOnupdatestart);

    // https://w3c.github.io/media-source/#dom-sourcebuffer-onupdate
    event_handler!(update, GetOnupdate, SetOnupdate);

    // https://w3c.github.io/media-source/#dom-sourcebuffer-onupdateend
    event_handler!(updateend, GetOnupdateend, SetOnupdateend);

    // https://w3c.github.io/media-source/#dom-sourcebuffer-onerror
    event_handler!(error, GetOnerror, SetOnerror);

    // https://w3c.github.io/media-source/#dom-sourcebuffer-onabort
    event_handler!(abort, GetOnabort, SetOnabort);
}
