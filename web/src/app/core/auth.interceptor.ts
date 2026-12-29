import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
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

  return next(authorised).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401 || isAuthCall) return throwError(() => error);

      return auth.refresh().then((ok) => ok).then(() => {
        const refreshed = auth.token();
        if (!refreshed) throw error;
        return next(request.clone({ setHeaders: { Authorization: `Bearer ${refreshed}` }, withCredentials: true }));
      }).catch(async () => {
        await router.navigate(['/login']);
        return throwError(() => error);
      });
    })
  );
};
