/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/. */

use std::cell::Cell;

use dom_struct::dom_struct;
use js::context::JSContext;
use js::rust::HandleObject;
use script_bindings::reflector::reflect_dom_object_with_proto;
use script_bindings::script_runtime::temp_cx;
use servo_media::ServoMedia;
use servo_media::SupportsMediaType;
use stylo_atoms::Atom;

use crate::dom::bindings::codegen::Bindings::MediaSourceBinding::{
    EndOfStreamError, MediaSourceMethods, ReadyState,
};
use crate::dom::bindings::error::{Error, ErrorResult, Fallible};
use crate::dom::bindings::inheritance::Castable;
use crate::dom::bindings::num::Finite;
use crate::dom::bindings::refcounted::Trusted;
use crate::dom::bindings::reflector::DomGlobal;
use crate::dom::bindings::root::{Dom, DomRoot, MutNullableDom};
use crate::dom::bindings::str::DOMString;
use crate::dom::eventtarget::EventTarget;
use crate::dom::globalscope::GlobalScope;
use crate::dom::html::htmlmediaelement::HTMLMediaElement;
use crate::dom::media::sourcebuffer::SourceBuffer;
use crate::dom::media::sourcebufferlist::SourceBufferList;
use crate::dom::timeranges::TimeRangesContainer;
use crate::dom::window::Window;

#[dom_struct]
pub(crate) struct MediaSource {
    eventtarget: EventTarget,
    source_buffers: Dom<SourceBufferList>,
    active_source_buffers: Dom<SourceBufferList>,
    #[ignore_malloc_size_of = "WebIDL enum"]
    ready_state: Cell<ReadyState>,
    duration: Cell<f64>,
    next_track_id: Cell<usize>,
    media_element: MutNullableDom<HTMLMediaElement>,
}

impl MediaSource {
    pub(crate) fn new_inherited(
        source_buffers: &SourceBufferList,
        active_source_buffers: &SourceBufferList,
    ) -> MediaSource {
        MediaSource {
            eventtarget: EventTarget::new_inherited(),
            source_buffers: Dom::from_ref(source_buffers),
            active_source_buffers: Dom::from_ref(active_source_buffers),
            ready_state: Cell::new(ReadyState::Closed),
            duration: Cell::new(f64::NAN),
            next_track_id: Cell::new(0),
            media_element: MutNullableDom::new(None),
        }
    }

    pub(crate) fn new_with_proto(
        cx: &mut JSContext,
        global: &GlobalScope,
        proto: Option<HandleObject>,
    ) -> DomRoot<MediaSource> {
        let source_buffers = SourceBufferList::new(cx, global);
        let active_source_buffers = SourceBufferList::new(cx, global);
        reflect_dom_object_with_proto(
            cx,
            Box::new(MediaSource::new_inherited(
                &source_buffers,
                &active_source_buffers,
            )),
            global,
            proto,
        )
    }

    pub(crate) fn is_type_supported(mime_type: &str) -> bool {
        if mime_type.is_empty() {
            return false;
        }
        ServoMedia::get().can_play_type(mime_type) != SupportsMediaType::No
    }

    pub(crate) fn ready_state(&self) -> ReadyState {
        self.ready_state.get()
    }

    pub(crate) fn is_attached_buffer(&self, buffer: &SourceBuffer) -> bool {
        self.source_buffers.contains(buffer)
    }

    pub(crate) fn attach_to_media_element(&self, element: &HTMLMediaElement) -> bool {
        if self.media_element.get().is_some() || self.ready_state.get() != ReadyState::Closed {
            return false;
        }
        self.media_element.set(Some(element));
        self.ready_state.set(ReadyState::Open);

        let this = Trusted::new(self);
        self.global()
            .task_manager()
            .media_element_task_source()
            .queue(task!(media_source_open: move |cx| {
                let this = this.root();
                this.upcast::<EventTarget>().fire_event(cx, Atom::from("sourceopen"));
            }));
        true
    }

    pub(crate) fn detach_from_media_element(&self) {
        if self.media_element.get().is_none() {
            return;
        }
        self.media_element.set(None);
        self.ready_state.set(ReadyState::Closed);
        self.duration.set(f64::NAN);
        self.source_buffers.clear();
        self.active_source_buffers.clear();

        let this = Trusted::new(self);
        self.global()
            .task_manager()
            .media_element_task_source()
            .queue(task!(media_source_close: move |cx| {
                let this = this.root();
                this.upcast::<EventTarget>().fire_event(cx, Atom::from("sourceclose"));
            }));
    }

    pub(crate) fn reopen_if_ended(&self) {
        if self.ready_state.get() == ReadyState::Ended {
            self.ready_state.set(ReadyState::Open);
            let this = Trusted::new(self);
            self.global()
                .task_manager()
                .media_element_task_source()
                .queue(task!(media_source_reopen: move |cx| {
                    let this = this.root();
                    this.upcast::<EventTarget>().fire_event(cx, Atom::from("sourceopen"));
                }));
        }
    }

    pub(crate) fn push_buffer_data(&self, track_id: usize, data: Vec<u8>) -> Result<(), ()> {
        let Some(element) = self.media_element.get() else {
            return Err(());
        };
        element.push_mse_data(track_id, data)
    }

    pub(crate) fn player_buffered(&self) -> Option<TimeRangesContainer> {
        self.media_element.get().map(|el| el.player_buffered())
    }
}

impl MediaSourceMethods<crate::DomTypeHolder> for MediaSource {
    /// <https://w3c.github.io/media-source/#dom-mediasource-constructor>
    fn Constructor(
        cx: &mut JSContext,
        window: &Window,
        proto: Option<HandleObject>,
    ) -> DomRoot<MediaSource> {
        MediaSource::new_with_proto(cx, &window.global(), proto)
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-sourcebuffers>
    fn SourceBuffers(&self) -> DomRoot<SourceBufferList> {
        DomRoot::from_ref(&*self.source_buffers)
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-activesourcebuffers>
    fn ActiveSourceBuffers(&self) -> DomRoot<SourceBufferList> {
        DomRoot::from_ref(&*self.active_source_buffers)
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-readystate>
    fn ReadyState(&self) -> ReadyState {
        self.ready_state.get()
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-duration>
    fn Duration(&self) -> f64 {
        if self.ready_state.get() == ReadyState::Closed {
            return f64::NAN;
        }
        self.duration.get()
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-duration>
    fn SetDuration(&self, value: f64) -> ErrorResult {
        if value.is_nan() || value < 0.0 {
            return Err(Error::Type(c"Invalid duration".to_owned()));
        }
        if self.ready_state.get() != ReadyState::Open || self.source_buffers.any_updating() {
            return Err(Error::InvalidState(None));
        }
        self.duration.set(value);
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-addsourcebuffer>
    #[expect(unsafe_code)]
    fn AddSourceBuffer(&self, type_: DOMString) -> Fallible<DomRoot<SourceBuffer>> {
        if type_.is_empty() {
            return Err(Error::Type(c"Empty MIME type".to_owned()));
        }
        if !Self::is_type_supported(&type_.str()) {
            return Err(Error::NotSupported(None));
        }
        if self.ready_state.get() != ReadyState::Open {
            return Err(Error::InvalidState(None));
        }
        let track_id = self.next_track_id.get();
        self.next_track_id.set(track_id + 1);

        let mut cx = unsafe { temp_cx() };
        let buffer = SourceBuffer::new(&mut cx, &self.global(), self, type_, track_id);
        self.source_buffers.add(&buffer);
        self.active_source_buffers.add(&buffer);
        Ok(buffer)
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-removesourcebuffer>
    fn RemoveSourceBuffer(&self, source_buffer: &SourceBuffer) -> ErrorResult {
        if !self.source_buffers.contains(source_buffer) {
            return Err(Error::NotFound(None));
        }
        self.active_source_buffers.remove(source_buffer);
        self.source_buffers.remove(source_buffer);
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-endofstream>
    fn EndOfStream(&self, _error: Option<EndOfStreamError>) -> ErrorResult {
        if self.ready_state.get() != ReadyState::Open || self.source_buffers.any_updating() {
            return Err(Error::InvalidState(None));
        }
        self.ready_state.set(ReadyState::Ended);
        if let Some(element) = self.media_element.get() {
            let _ = element.end_of_mse_stream();
        }
        let this = Trusted::new(self);
        self.global()
            .task_manager()
            .media_element_task_source()
            .queue(task!(media_source_ended: move |cx| {
                let this = this.root();
                this.upcast::<EventTarget>().fire_event(cx, Atom::from("sourceended"));
            }));
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-setliveseekablerange>
    fn SetLiveSeekableRange(&self, start: Finite<f64>, end: Finite<f64>) -> ErrorResult {
        if self.ready_state.get() != ReadyState::Open {
            return Err(Error::InvalidState(None));
        }
        if *start < 0.0 || *start > *end {
            return Err(Error::Type(c"Invalid live seekable range".to_owned()));
        }
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-clearliveseekablerange>
    fn ClearLiveSeekableRange(&self) -> ErrorResult {
        if self.ready_state.get() != ReadyState::Open {
            return Err(Error::InvalidState(None));
        }
        Ok(())
    }

    /// <https://w3c.github.io/media-source/#dom-mediasource-istypesupported>
    fn IsTypeSupported(_window: &Window, type_: DOMString) -> bool {
        Self::is_type_supported(&type_.str())
    }

    // https://w3c.github.io/media-source/#dom-mediasource-onsourceopen
    event_handler!(sourceopen, GetOnsourceopen, SetOnsourceopen);

    // https://w3c.github.io/media-source/#dom-mediasource-onsourceended
    event_handler!(sourceended, GetOnsourceended, SetOnsourceended);

    // https://w3c.github.io/media-source/#dom-mediasource-onsourceclose
    event_handler!(sourceclose, GetOnsourceclose, SetOnsourceclose);
}
