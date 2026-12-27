/*
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 */
package org.servo.servoview

import android.app.Service
import android.content.Intent
import android.os.Binder
import android.os.IBinder

/**
 * Isolated Android service host for sandboxed Servo content processes
 * (`android:isolatedProcess="true"`).
 */
class IsolatedContentService : Service() {
    private val binder = LocalBinder()

    inner class LocalBinder : Binder() {
        fun getService(): IsolatedContentService = this@IsolatedContentService
    }

    override fun onBind(intent: Intent?): IBinder = binder
}
