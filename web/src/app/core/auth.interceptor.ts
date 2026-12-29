import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * Attaches the bearer token, refreshes once on a 401, and sends the user to the
 * sign-in screen when the session is genuinely gone.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  const isAuthCall = request.url.includes('/api/auth/login') || request.url.includes('/api/auth/refresh');
  const token = auth.token();
  const authorised = token && !isAuthCall
    ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` }, withCredentials: true })
    : request.clone({ withCredentials: true });

  const signOut = () => from(router.navigate(['/login'])).pipe(switchMap(() => throwError(() => new Error('session expired'))));

  return next(authorised).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401 || isAuthCall) {
        return throwError(() => error);
      }

      // One refresh attempt, then the retried request carries the new token.
      return from(auth.refresh()).pipe(
        switchMap((ok) => {
          const refreshed = auth.token();
          if (!ok || !refreshed) {
            return signOut();
          }
          return next(request.clone({ setHeaders: { Authorization: `Bearer ${refreshed}` }, withCredentials: true }));
        }),
        catchError(() => signOut())
      );
    })
  );
};
